// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Lays out a formula in the typeface of the text round it.</summary>
internal static class MathLayout
{
    /// <summary>The height of the maths axis, where fraction bars sit, as a fraction of the size.</summary>
    private const float AxisHeight = 0.27F;

    /// <summary>The thickness of fraction bars and root signs as a fraction of the size.</summary>
    private const float RuleThickness = 0.05F;

    /// <summary>The gap between a fraction bar and its parts as a fraction of the size.</summary>
    private const float FractionGap = 0.12F;

    /// <summary>How far a superscript is raised as a fraction of the size.</summary>
    private const float SuperscriptRise = 0.42F;

    /// <summary>How far a subscript is lowered as a fraction of the size.</summary>
    private const float SubscriptDrop = 0.2F;

    /// <summary>How far a subscript is lowered when there is a superscript too, as a fraction of the size.</summary>
    private const float SubscriptDropWithSuperscript = 0.4F;

    /// <summary>The space either side of an operator as a fraction of the size.</summary>
    private const float OperatorSpace = 0.18F;

    /// <summary>The width of a root sign as a fraction of the size.</summary>
    private const float RootWidth = 0.6F;

    /// <summary>The thinnest a rule is drawn, in points.</summary>
    private const float MinimumRule = 0.4F;

    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>The deepest a formula is laid out, a guard against stack exhaustion.</summary>
    private const int MaximumDepth = 64;

    /// <summary>The operators that take no space either side of them.</summary>
    private const string TightOperators = "()[],!";

    /// <summary>The points of a root sign: across as a fraction of the sign's width, and up as a fraction of the height it covers.</summary>
    private static readonly (float Across, float Up)[] RootSign = [(0F, 0.3F), (0.25F, 0.375F), (0.5F, 0F)];

    /// <summary>Lays out a formula.</summary>
    /// <param name="node">The formula.</param>
    /// <param name="format">The formatting of the text round it.</param>
    /// <returns>The laid out formula.</returns>
    /// <exception cref="InvalidOperationException">The formatting has no typeface.</exception>
    internal static MathBox Lay(PdfMathNode node, ResolvedCharacter format)
    {
        var family = format.Family ?? throw new InvalidOperationException("Text has no typeface.");
        return Lay(node, new(family, format.Size, format.Color, format.Bold), 0, true);
    }

    /// <summary>Lays out one node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep the node is.</param>
    /// <param name="first">Whether the node starts its row, so an operator has no space before it.</param>
    /// <returns>The box.</returns>
    private static MathBox Lay(PdfMathNode node, in MathStyle style, int depth, bool first) => depth > MaximumDepth ? new() : node switch
    {
        PdfMathText text => LayText(text, style, first),
        PdfMathRow row => LayRow(row.Items, style, depth),
        PdfMathFraction fraction => LayFraction(fraction, style, depth),
        PdfMathScripts scripts => LayScripts(scripts, style, depth),
        PdfMathRoot root => LayRoot(root, style, depth),
        PdfMathFenced fenced => LayFenced(fenced, style, depth),
        _ => new(),
    };

    /// <summary>Lays out text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="first">Whether it starts its row.</param>
    /// <returns>The box.</returns>
    private static MathBox LayText(PdfMathText text, in MathStyle style, bool first)
    {
        var font = style.Family.Select(style.Bold, IsItalic(text));
        var space = HasSpace(text, first) ? style.Size * OperatorSpace : 0F;
        var box = new MathBox { Width = font.Measure(text.Text, style.Size) + space + space, Ascent = font.GetAscent(style.Size), Descent = MathF.Abs(font.GetDescent(style.Size)) };
        if (text.Text.Length > 0)
        {
            box.Pieces.Add(new(space, 0F, text.Text, font, style.Size, style.Color, null, false));
        }

        return box;
    }

    /// <summary>Determines whether text is drawn in italic: a single letter that names a variable.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool IsItalic(PdfMathText text) => text.Kind == PdfMathTextKind.Identifier && text.Text.Length == 1 && char.IsLetter(text.Text[0]);

    /// <summary>Determines whether text has space either side: an operator that is not first in its row and is not a bracket or comma.</summary>
    /// <param name="text">The text.</param>
    /// <param name="first">Whether it starts its row.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    private static bool HasSpace(PdfMathText text, bool first) =>
        text.Kind == PdfMathTextKind.Operator && !first && !(text.Text.Length == 1 && TightOperators.Contains(text.Text[0], StringComparison.Ordinal));

    /// <summary>Lays out pieces one after another.</summary>
    /// <param name="items">The pieces.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep the row is.</param>
    /// <returns>The box.</returns>
    private static MathBox LayRow(IReadOnlyList<PdfMathNode> items, in MathStyle style, int depth)
    {
        var box = new MathBox();
        for (var i = 0; i < items.Count; i++)
        {
            var part = Lay(items[i], style, depth + 1, i == 0);
            box.Add(part, box.Width, 0F);
            box.Width += part.Width;
            box.Ascent = MathF.Max(box.Ascent, part.Ascent);
            box.Descent = MathF.Max(box.Descent, part.Descent);
        }

        return box;
    }

    /// <summary>Lays out a fraction.</summary>
    /// <param name="fraction">The fraction.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The box.</returns>
    private static MathBox LayFraction(PdfMathFraction fraction, in MathStyle style, int depth)
    {
        var inner = style.Shrink();
        var top = Lay(fraction.Numerator, inner, depth + 1, true);
        var bottom = Lay(fraction.Denominator, inner, depth + 1, true);
        var thickness = MathF.Max(MinimumRule, style.Size * RuleThickness);
        var gap = style.Size * FractionGap;
        var axis = style.Size * AxisHeight;
        var pad = style.Size * OperatorSpace * Half;
        var width = MathF.Max(top.Width, bottom.Width) + pad + pad;
        var box = new MathBox { Width = width };
        var topBaseline = axis + (thickness * Half) + gap + top.Descent;
        var bottomBaseline = axis - (thickness * Half) - gap - bottom.Ascent;
        box.Add(top, (width - top.Width) * Half, topBaseline);
        box.Add(bottom, (width - bottom.Width) * Half, bottomBaseline);
        box.Pieces.Add(new(0F, 0F, null, null, 0F, style.Color, new PdfComponentPath().Rectangle(0F, axis - (thickness * Half), width, thickness), true));
        box.Ascent = topBaseline + top.Ascent;
        box.Descent = MathF.Max(0F, -(bottomBaseline - bottom.Descent));
        return box;
    }

    /// <summary>Lays out a base with scripts.</summary>
    /// <param name="scripts">The node.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The box.</returns>
    private static MathBox LayScripts(PdfMathScripts scripts, in MathStyle style, int depth)
    {
        var box = Lay(scripts.Base, style, depth + 1, true);
        var baseWidth = box.Width;
        var inner = style.Shrink();
        var extra = 0F;
        if (scripts.Superscript is { } superscript)
        {
            var raised = Lay(superscript, inner, depth + 1, true);
            var rise = MathF.Max(style.Size * SuperscriptRise, box.Ascent - (raised.Ascent * Half));
            box.Add(raised, baseWidth, rise);
            box.Ascent = MathF.Max(box.Ascent, rise + raised.Ascent);
            extra = raised.Width;
        }

        if (scripts.Subscript is { } subscript)
        {
            var lowered = Lay(subscript, inner, depth + 1, true);
            var drop = style.Size * (scripts.Superscript is null ? SubscriptDrop : SubscriptDropWithSuperscript);
            box.Add(lowered, baseWidth, -drop);
            box.Descent = MathF.Max(box.Descent, drop + lowered.Descent);
            extra = MathF.Max(extra, lowered.Width);
        }

        box.Width = baseWidth + extra;
        return box;
    }

    /// <summary>Lays out a root.</summary>
    /// <param name="root">The root.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The box.</returns>
    private static MathBox LayRoot(PdfMathRoot root, in MathStyle style, int depth)
    {
        var radicand = Lay(root.Radicand, style, depth + 1, true);
        var thickness = MathF.Max(MinimumRule, style.Size * RuleThickness);
        var gap = style.Size * FractionGap;
        var sign = style.Size * RootWidth;
        var index = root.Index is { } degree ? Lay(degree, style.Shrink().Shrink(), depth + 1, true) : null;
        var lead = index is null ? 0F : MathF.Max(0F, index.Width - (sign * Half));
        var top = radicand.Ascent + gap;
        var bottom = -radicand.Descent;
        var height = top - bottom;
        var path = new PdfComponentPath();
        foreach (var (across, up) in RootSign)
        {
            var x = lead + (sign * across);
            var y = bottom + (height * up);
            _ = path.Count == 0 ? path.MoveTo(x, y) : path.LineTo(x, y);
        }

        _ = path.LineTo(lead + sign, top).LineTo(lead + sign + radicand.Width + gap, top);
        var box = new MathBox { Width = lead + sign + radicand.Width + gap, Ascent = top + thickness, Descent = radicand.Descent };
        box.Pieces.Add(new(0F, 0F, null, null, thickness, style.Color, path, false));
        box.Add(radicand, lead + sign, 0F);
        if (index is not null)
        {
            var rise = bottom + (height * Half) + index.Descent;
            box.Add(index, 0F, rise);
            box.Ascent = MathF.Max(box.Ascent, rise + index.Ascent);
        }

        return box;
    }

    /// <summary>Lays out content between brackets that grow to its height.</summary>
    /// <param name="fenced">The node.</param>
    /// <param name="style">The typeface, size and colour.</param>
    /// <param name="depth">How deep it is.</param>
    /// <returns>The box.</returns>
    private static MathBox LayFenced(PdfMathFenced fenced, in MathStyle style, int depth)
    {
        var content = Lay(fenced.Content, style, depth + 1, true);
        var font = style.Family.Select(style.Bold, false);
        var natural = font.GetAscent(style.Size) + MathF.Abs(font.GetDescent(style.Size));
        var needed = content.Ascent + content.Descent;
        var size = needed > natural ? style.Size * (needed / natural) : style.Size;
        var shift = (content.Ascent - content.Descent - (font.GetAscent(size) - MathF.Abs(font.GetDescent(size)))) * Half;
        var box = new MathBox();
        if (fenced.Open.Length > 0)
        {
            box.Pieces.Add(new(0F, shift, fenced.Open, font, size, style.Color, null, false));
            box.Width = font.Measure(fenced.Open, size);
        }

        box.Add(content, box.Width, 0F);
        box.Width += content.Width;
        if (fenced.Close.Length > 0)
        {
            box.Pieces.Add(new(box.Width, shift, fenced.Close, font, size, style.Color, null, false));
            box.Width += font.Measure(fenced.Close, size);
        }

        box.Ascent = MathF.Max(content.Ascent, font.GetAscent(size) + shift);
        box.Descent = MathF.Max(content.Descent, MathF.Abs(font.GetDescent(size)) - shift);
        return box;
    }

    /// <summary>The typeface, size and colour a part of a formula is drawn in.</summary>
    /// <param name="Family">The typeface.</param>
    /// <param name="Size">The size.</param>
    /// <param name="Color">The colour.</param>
    /// <param name="Bold">Whether it is bold.</param>
    private readonly record struct MathStyle(PdfFontFamily Family, float Size, PdfCanvasColor Color, bool Bold)
    {
        /// <summary>The size of a fraction's parts and of scripts as a fraction of the size round them.</summary>
        private const float ScriptScale = 0.75F;

        /// <summary>The smallest size parts are shrunk to, in points.</summary>
        private const float MinimumSize = 5F;

        /// <summary>Makes the style of a script or a fraction's part.</summary>
        /// <returns>The smaller style.</returns>
        internal MathStyle Shrink() => this with { Size = MathF.Max(MinimumSize, Size * ScriptScale) };
    }
}
