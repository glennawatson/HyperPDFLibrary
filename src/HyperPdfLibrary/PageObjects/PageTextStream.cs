// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace HyperPdfLibrary.PageObjects;

/// <summary>
/// The text a page's text objects show, in content order, with each character traced to its glyph. Text objects on one line
/// join with a space where a gap stands for one, and lines are separated by a line end that no glyph stands for.
/// </summary>
[DebuggerDisplay("PageTextStream: {Text.Length} characters")]
internal sealed class PageTextStream
{
    /// <summary>How far, as a multiple of the font size, two glyphs' baselines may be apart and still be on one line.</summary>
    private const float SameRowShare = 0.6F;

    /// <summary>The gap, as a multiple of the font size, that reads as a space between text objects.</summary>
    private const float SpaceShare = 0.15F;

    /// <summary>How close two directions' dot product must be to 1 for them to run the same way.</summary>
    private const float SameDirection = 0.99F;

    /// <summary>The character between a form's text and the text around it; search text never holds it.</summary>
    private const char Boundary = '\0';

    /// <summary>The characters of the text and the glyphs they come from.</summary>
    private readonly List<CharSource> _sources = [];

    /// <summary>The text being built.</summary>
    private readonly StringBuilder _builder = new();

    /// <summary>The last glyph added.</summary>
    private (PdfTextObject Text, int Glyph)? _last;

    /// <summary>Gets the text.</summary>
    internal string Text { get; private set; } = string.Empty;

    /// <summary>Gets where each character of the text came from.</summary>
    internal IReadOnlyList<CharSource> Sources => _sources;

    /// <summary>Reads a page's text objects.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="searchForms">Whether the text inside form objects is read too, each drawing of a form on its own.</param>
    /// <param name="notes">Receives notes on text that cannot be searched.</param>
    /// <returns>The text.</returns>
    internal static PageTextStream Read(PdfPageContent content, bool searchForms, List<string> notes)
    {
        var stream = new PageTextStream();
        var (forms, unmapped) = stream.AddContent(content, searchForms);
        stream.Text = stream._builder.ToString();
        if (forms > 0 && !searchForms)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"Text inside the page's {forms} form object(s) is not searched or changed, since a form may be drawn in other places too."));
        }

        if (unmapped > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"{unmapped} glyph(s) have no Unicode text, so they cannot be searched."));
        }

        return stream;
    }

    /// <summary>Gets the size a character's glyph is drawn at in user space.</summary>
    /// <param name="text">The text object.</param>
    /// <returns>The size.</returns>
    internal static float ScaleOf(PdfTextObject text) => text.FontSize > 0 ? PdfPageContentTextReplacement.GetSize(text) / text.FontSize : 1F;

    /// <summary>Adds the glyphs of a content's text objects, and of its forms' when asked.</summary>
    /// <param name="content">The content.</param>
    /// <param name="searchForms">Whether forms are read too.</param>
    /// <returns>The number of forms met and of glyphs with no Unicode text.</returns>
    private (int Forms, int Unmapped) AddContent(PdfPageContent content, bool searchForms)
    {
        var forms = 0;
        var unmapped = 0;
        foreach (var item in content.Objects)
        {
            if (item.IsDeleted)
            {
                continue;
            }

            if (item is PdfTextObject text)
            {
                unmapped += Add(text);
                continue;
            }

            if (item is not PdfFormObject form)
            {
                continue;
            }

            forms++;
            if (!searchForms)
            {
                continue;
            }

            // A form's drawing is its own run of text: no match may start outside it and end inside it.
            AddBoundary();
            var (nested, nestedUnmapped) = AddContent(form.GetContent(), searchForms);
            forms += nested;
            unmapped += nestedUnmapped;
            AddBoundary();
        }

        return (forms, unmapped);
    }

    /// <summary>Adds a character no search text holds, and starts afresh, so no match runs across it.</summary>
    private void AddBoundary()
    {
        AddVirtual(Boundary);
        _last = null;
    }

    /// <summary>Adds a text object's glyphs.</summary>
    /// <param name="text">The text object.</param>
    /// <returns>The number of glyphs with no Unicode text.</returns>
    private int Add(PdfTextObject text)
    {
        var unmapped = 0;
        for (var i = 0; i < text.GlyphCount; i++)
        {
            if (text.IsGlyphRemoved(i))
            {
                continue;
            }

            var glyphText = text.GetGlyphText(i);
            if (glyphText.IsEmpty)
            {
                unmapped++;
                continue;
            }

            if (_last is { } last && !ReferenceEquals(last.Text, text))
            {
                AddSeparator(last.Text, last.Glyph, text, i, glyphText[0]);
            }

            for (var c = 0; c < glyphText.Length; c++)
            {
                _ = _builder.Append(glyphText[c]);
                _sources.Add(new(text, i, c, glyphText.Length));
            }

            _last = (text, i);
        }

        return unmapped;
    }

    /// <summary>Adds what stands between two text objects: a line end when they are on different lines, a space for a gap, or nothing.</summary>
    /// <param name="before">The earlier text object.</param>
    /// <param name="beforeGlyph">Its last glyph.</param>
    /// <param name="after">The later text object.</param>
    /// <param name="afterGlyph">Its first glyph.</param>
    /// <param name="firstChar">The later glyph's first character.</param>
    private void AddSeparator(PdfTextObject before, int beforeGlyph, PdfTextObject after, int afterGlyph, char firstChar)
    {
        var direction = PdfPageContentTextReplacement.GetDirection(before);
        var size = PdfPageContentTextReplacement.GetSize(after);
        var delta = after.Glyphs[afterGlyph].Origin - before.Glyphs[beforeGlyph].Origin;
        var across = MathF.Abs((direction.X * delta.Y) - (direction.Y * delta.X));
        var along = Vector2.Dot(direction, delta) - (before.Glyphs[beforeGlyph].Advance * ScaleOf(before));
        if (Vector2.Dot(direction, PdfPageContentTextReplacement.GetDirection(after)) < SameDirection || across > size * SameRowShare || along < -size)
        {
            AddVirtual('\n');
            return;
        }

        // A separator follows a glyph already appended, so the text is never empty here.
        if (along > size * SpaceShare && !char.IsWhiteSpace(_builder[^1]) && !char.IsWhiteSpace(firstChar))
        {
            AddVirtual(' ');
        }
    }

    /// <summary>Adds a character no glyph stands for.</summary>
    /// <param name="c">The character.</param>
    private void AddVirtual(char c)
    {
        _ = _builder.Append(c);
        _sources.Add(default);
    }

    /// <summary>Where a character of the page text came from.</summary>
    /// <param name="Text">The text object, or <see langword="null"/> for a character no glyph stands for.</param>
    /// <param name="Glyph">The glyph.</param>
    /// <param name="Offset">The character's place in the glyph's text.</param>
    /// <param name="Length">The length of the glyph's text.</param>
    internal readonly record struct CharSource(PdfTextObject? Text, int Glyph, int Offset, int Length);
}
