// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.PageObjects;

/// <summary>
/// Replaces text found by searching a page: <see cref="Plan"/> finds every match, even across text objects and styles, and
/// says which glyphs it covers and whether it can be replaced safely, without changing anything; <see cref="Apply(PdfPageContent, PdfTextEditPlan)"/> then makes
/// the changes in the page content. Matches inside ligatures, over line ends, in right-to-left text, in tagged content or that
/// would overlap the text after them are refused rather than risk damaging other content. Text inside form objects, which may
/// be drawn in other places, is searched only when <see cref="PdfTextEditOptions.SearchForms"/> is set, and then only the
/// drawings whose matches are applied change. Nothing reaches the file until <see cref="PdfPageContentApplication.Apply(PdfPageContent)"/>
/// is called, so a page content can be dropped to undo. This is not redaction: the old text may still be recovered from the file.
/// </summary>
public static class PdfTextSearchEditing
{
    /// <summary>How much wider, in user space units, new text may be than the old before it overflows.</summary>
    private const float OverflowSlack = 0.5F;

    /// <summary>The smallest share of its size new text is shrunk to.</summary>
    private const float SmallestShrink = 0.5F;

    /// <summary>Finds the matches of a search on a page and works out what replacing them would do, without changing anything.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="find">The text to find.</param>
    /// <param name="replacement">The new text; empty removes the matches.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="find"/> is empty.</exception>
    public static PdfTextEditPlan Plan(PdfPageContent content, string find, string replacement, PdfTextEditOptions? options)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrEmpty(find);
        ArgumentNullException.ThrowIfNull(replacement);
        var settings = options ?? PdfTextEditOptions.Default;
        var notes = new List<string>();
        var stream = PageTextStream.Read(content, settings.SearchForms, notes);
        var comparison = settings.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var matches = new List<PdfTextMatch>();

        // A line end matches a space, so a phrase that wraps is found and then refused with its reason.
        var searched = stream.Text.Replace('\n', ' ');
        var at = searched.IndexOf(find, comparison);
        while (at >= 0)
        {
            if (MakeMatch(stream, at, at + find.Length, replacement, settings) is { } match)
            {
                matches.Add(match);
            }

            at = searched.IndexOf(find, at + find.Length, comparison);
        }

        return new(content, replacement, settings, matches, notes);
    }

    /// <summary>Replaces the matches of a plan that are not refused.</summary>
    /// <param name="content">The page content the plan was made for.</param>
    /// <param name="plan">The plan.</param>
    /// <returns>The number of matches replaced.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan was made for another page content.</exception>
    public static int Apply(PdfPageContent content, PdfTextEditPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return Apply(content, plan, plan.Matches);
    }

    /// <summary>Replaces chosen matches of a plan, skipping any that are refused.</summary>
    /// <param name="content">The page content the plan was made for.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="matches">The matches to replace, taken from the plan's <see cref="PdfTextEditPlan.Matches"/>.</param>
    /// <returns>The number of matches replaced.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan was made for another page content, or a match is not one of the plan's.</exception>
    public static int Apply(PdfPageContent content, PdfTextEditPlan plan, IReadOnlyCollection<PdfTextMatch> matches)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(matches);
        if (!ReferenceEquals(plan.Content, content))
        {
            throw new ArgumentException("The plan was made for another page content.", nameof(plan));
        }

        foreach (var match in matches)
        {
            if (!IsInPlan(plan, match))
            {
                throw new ArgumentException("A match is not one of the plan's.", nameof(matches));
            }
        }

        var applied = 0;
        foreach (var match in matches)
        {
            if (!match.CanApply || IsAlreadyChanged(match))
            {
                continue;
            }

            Replace(plan, match);
            applied++;
        }

        return applied;
    }

    /// <summary>Removes a match's glyphs and writes the new text at the first one.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="match">The match.</param>
    private static void Replace(PdfTextEditPlan plan, PdfTextMatch match)
    {
        var first = match.Parts[0];
        var origin = first.Text.Glyphs[first.FirstGlyph].Origin;
        foreach (var part in match.Parts)
        {
            for (var g = part.FirstGlyph; g < part.FirstGlyph + part.GlyphCount; g++)
            {
                _ = part.Text.RemoveGlyph(g);
            }
        }

        if (plan.Replacement.Length == 0)
        {
            return;
        }

        // Every parsed object has its owner set: the page content, or the form drawing whose content is then written as a new form.
        var options = plan.Options;
        PdfPageContentTextReplacement.WriteAt(first.Text.RequireOwner(), first.Text, origin, plan.Replacement, options.Font, match.Size, options.Fallback);
    }

    /// <summary>Makes a match of a range of the page text.</summary>
    /// <param name="stream">The page text.</param>
    /// <param name="start">The match's start.</param>
    /// <param name="end">The match's end.</param>
    /// <param name="replacement">The new text.</param>
    /// <param name="options">The options.</param>
    /// <returns>The match, or <see langword="null"/> for a gap with no glyphs or a range crossing a form boundary.</returns>
    private static PdfTextMatch? MakeMatch(PageTextStream stream, int start, int end, string replacement, PdfTextEditOptions options)
    {
        var text = stream.Text[start..end];
        var parts = FindParts(stream, start, end, out var bounds);
        if (parts.Count == 0)
        {
            return null;
        }

        var size = PdfPageContentTextReplacement.GetSize(parts[0].Text);
        var issue = FindIssue(stream, start, end, parts, options);
        if (issue == PdfTextEditIssue.None)
        {
            issue = FitWidth(stream, end, parts, replacement, options, ref size);
        }

        return new(text, bounds, parts, size, issue, issue == PdfTextEditIssue.None ? null : Describe(issue)) { Form = parts[0].Text.RequireOwner().FormObject };
    }

    /// <summary>Groups a range's characters into the glyphs of each text object, and finds their boxes together.</summary>
    /// <param name="stream">The page text.</param>
    /// <param name="start">The range's start.</param>
    /// <param name="end">The range's end.</param>
    /// <param name="bounds">The glyphs' boxes together.</param>
    /// <returns>The parts.</returns>
    private static List<PdfTextMatchPart> FindParts(PageTextStream stream, int start, int end, out PdfRectangle bounds)
    {
        var parts = new List<PdfTextMatchPart>();
        bounds = default;
        var any = false;
        for (var i = start; i < end; i++)
        {
            var source = stream.Sources[i];
            if (source.Text is not { } text)
            {
                if (stream.Text[i] == '\0')
                {
                    parts.Clear();
                    return parts;
                }

                continue;
            }

            var box = text.Glyphs[source.Glyph].Box;
            bounds = any ? new(Math.Min(bounds.Left, box.Left), Math.Min(bounds.Bottom, box.Bottom), Math.Max(bounds.Right, box.Right), Math.Max(bounds.Top, box.Top)) : box;
            any = true;
            if (parts.Count > 0 && ReferenceEquals(parts[^1].Text, text) && source.Glyph <= parts[^1].FirstGlyph + parts[^1].GlyphCount)
            {
                var last = parts[^1];
                parts[^1] = last with { GlyphCount = source.Glyph - last.FirstGlyph + 1 };
                continue;
            }

            parts.Add(new(text, source.Glyph, 1));
        }

        return parts;
    }

    /// <summary>Finds why a match cannot be replaced safely, if it cannot.</summary>
    /// <param name="stream">The page text.</param>
    /// <param name="start">The match's start.</param>
    /// <param name="end">The match's end.</param>
    /// <param name="parts">The glyphs it covers.</param>
    /// <param name="options">The options.</param>
    /// <returns>The issue, or <see cref="PdfTextEditIssue.None"/>.</returns>
    private static PdfTextEditIssue FindIssue(PageTextStream stream, int start, int end, List<PdfTextMatchPart> parts, PdfTextEditOptions options)
    {
        if (stream.Text.AsSpan(start, end - start).Contains('\n'))
        {
            return PdfTextEditIssue.MultipleLines;
        }

        var first = stream.Sources[start];
        var last = stream.Sources[end - 1];
        if (first.Offset != 0 || last.Offset != last.Length - 1)
        {
            return PdfTextEditIssue.Ligature;
        }

        if (PdfNewTextMeasure.ReadsRightToLeft(stream.Text.AsSpan(start, end - start)))
        {
            return PdfTextEditIssue.RightToLeft;
        }

        return !options.AllowTaggedContent && parts.Exists(static p => p.Text.Marks.Count > 0) ? PdfTextEditIssue.TaggedContent : PdfTextEditIssue.None;
    }

    /// <summary>Checks that the new text fits before the text after the match, shrinking it when the options allow.</summary>
    /// <param name="stream">The page text.</param>
    /// <param name="end">The match's end.</param>
    /// <param name="parts">The glyphs it covers.</param>
    /// <param name="replacement">The new text.</param>
    /// <param name="options">The options.</param>
    /// <param name="size">The size to write at; it is lowered when the text is shrunk.</param>
    /// <returns><see cref="PdfTextEditIssue.Overflow"/> when it does not fit, else <see cref="PdfTextEditIssue.None"/>.</returns>
    private static PdfTextEditIssue FitWidth(PageTextStream stream, int end, List<PdfTextMatchPart> parts, string replacement, PdfTextEditOptions options, ref float size)
    {
        var followed = end < stream.Text.Length && stream.Text[end] is not ('\n' or '\0');
        if (!followed || replacement.Length == 0 || options.Overflow == PdfTextOverflow.Allow)
        {
            return PdfTextEditIssue.None;
        }

        var oldWidth = Width(parts);
        var newWidth = PdfNewTextMeasure.Builtin(options.Font, replacement, size);
        if (newWidth <= oldWidth + OverflowSlack)
        {
            return PdfTextEditIssue.None;
        }

        var share = oldWidth / newWidth;
        if (options.Overflow != PdfTextOverflow.Shrink || share < SmallestShrink)
        {
            return PdfTextEditIssue.Overflow;
        }

        size *= share;
        return PdfTextEditIssue.None;
    }

    /// <summary>Measures how far the covered glyphs reach along their line, from the first glyph's origin to the end of the last.</summary>
    /// <param name="parts">The glyphs.</param>
    /// <returns>The width in user space units.</returns>
    private static float Width(List<PdfTextMatchPart> parts)
    {
        var first = parts[0];
        var last = parts[^1];
        var direction = PdfPageContentTextReplacement.GetDirection(first.Text);
        var lastGlyph = last.Text.Glyphs[last.FirstGlyph + last.GlyphCount - 1];
        var reach = Vector2.Dot(direction, lastGlyph.Origin - first.Text.Glyphs[first.FirstGlyph].Origin);
        return reach + (lastGlyph.Advance * PageTextStream.ScaleOf(last.Text));
    }

    /// <summary>Determines whether a match is one of a plan's.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="match">The match.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool IsInPlan(PdfTextEditPlan plan, PdfTextMatch match)
    {
        foreach (var candidate in plan.Matches)
        {
            if (ReferenceEquals(candidate, match))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a match's glyphs were already removed, as when a plan is applied twice.</summary>
    /// <param name="match">The match.</param>
    /// <returns><see langword="true"/> when one of them was.</returns>
    private static bool IsAlreadyChanged(PdfTextMatch match)
    {
        foreach (var part in match.Parts)
        {
            if (part.Text.IsDeleted)
            {
                return true;
            }

            for (var glyph = part.FirstGlyph; glyph < part.FirstGlyph + part.GlyphCount; glyph++)
            {
                if (part.Text.IsGlyphRemoved(glyph))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Describes an issue in words.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The description.</returns>
    private static string Describe(PdfTextEditIssue issue) => issue switch
    {
        PdfTextEditIssue.Ligature => "The match starts or ends inside a glyph that shows several letters.",
        PdfTextEditIssue.MultipleLines => "The match runs over more than one line.",
        PdfTextEditIssue.RightToLeft => "Right-to-left text is not edited, since its glyph order cannot be changed safely.",
        PdfTextEditIssue.TaggedContent => "The match is in tagged content, and the new text would fall outside the structure tree.",
        _ => "The new text is wider than the old and would overlap the text after it.",
    };
}
