// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks metrics by character code, PostScript name and subset name for the standard fonts.</summary>
public sealed class StandardFontMetricsFuzzTests
{
    /// <summary>Width lookup by encoded code and by glyph name agrees for every font family and style.</summary>
    [Test]
    public void FontIdentityAndWidthsAgree() => Gen.Byte.Sample(static code =>
    {
        foreach (var font in Enum.GetValues<StandardFont>())
        {
            var metrics = StandardFonts.Get(font);
            var name = Encoding.ASCII.GetBytes(metrics.Name);
            var glyphName = FontEncodings.GetGlyphName(metrics.BuiltInEncoding, code);
            var hasWidth = metrics.TryGetWidth(code, out var byCode);
            var byNameFound = metrics.TryGetWidth(glyphName, out var byName);
            if (hasWidth != byNameFound || Math.Abs(byCode - byName) > float.Epsilon
                || StandardFonts.TryGet(name, out var found) != (font != StandardFont.None) || found != metrics
                || StandardFonts.Find([.. "ABCDEF+"u8, .. name]) != font)
            {
                return false;
            }

            if (font != StandardFont.None && !(HasValidDimensions(metrics) && MatchesStyle(metrics)))
            {
                return false;
            }
        }

        return StandardFonts.Get(StandardFont.None).BoundingBox == default && !StandardFonts.Get(StandardFont.Courier).TryGetWidth("a1"u8, out _)
            && StandardFonts.Find(new byte[FuzzInputs.MaximumTokens]) == StandardFont.None
            && StandardFonts.Find("AB1DEF+Times-Roman"u8) == StandardFont.None && StandardFonts.Find("ABxDEF+Times-Roman"u8) == StandardFont.None
            && StandardFonts.Find(" Times_Roman "u8) == StandardFont.TimesRoman && StandardFonts.Find("Times,Bold"u8) == StandardFont.TimesBold;
    });

    /// <summary>Checks the signs and extents of the metrics.</summary>
    /// <param name="metrics">The standard face.</param>
    /// <returns>Whether all dimensions fit their definitions.</returns>
    private static bool HasValidDimensions(StandardFontMetrics metrics) =>
        metrics.Ascent > 0 && metrics.Descent < 0 && metrics.BoundingBox.Height > 0 && metrics.CapHeight >= 0 && metrics.XHeight >= 0
        && metrics.StemV >= 0 && metrics.StemH >= 0;

    /// <summary>Compares descriptor flags with the face's named style.</summary>
    /// <param name="metrics">The standard face.</param>
    /// <returns>Whether the face's metrics describe its style.</returns>
    private static bool MatchesStyle(StandardFontMetrics metrics) =>
        metrics.IsItalic == (metrics.ItalicAngle < 0)
        && metrics.IsBold == metrics.Name.Contains("Bold", StringComparison.Ordinal)
        && metrics.IsFixedPitch == metrics.Name.StartsWith("Courier", StringComparison.Ordinal)
        && metrics.IsSerif == (metrics.IsFixedPitch || metrics.Name.StartsWith("Times", StringComparison.Ordinal))
        && metrics.IsSymbolic == (metrics.Font is StandardFont.Symbol or StandardFont.ZapfDingbats);
}
