// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Conformance;

/// <summary>
/// Replaces one non-embedded simple font with an embedded subset of the open font that has its metrics. The new font is a
/// symbolic TrueType font whose one cmap subtable maps each code straight to its glyph, so the document's encoding and
/// content stay as they are (ISO 19005-2 §6.2.11.6), with widths from the original that the program matches within one
/// unit (§6.2.11.5) and a ToUnicode map so the text can be read (§6.2.11.7.2).
/// </summary>
internal static class PdfAConversionSubstitute
{
    /// <summary>Embeds a substitute for a font.</summary>
    /// <param name="session">The conversion.</param>
    /// <param name="id">The font object.</param>
    /// <param name="font">The font dictionary.</param>
    /// <param name="used">The codes the font shows visibly, or <see langword="null"/> when it is not seen in any content.</param>
    /// <param name="usageUnknown">Whether the content could not be read, so every code may be used.</param>
    /// <returns><see langword="null"/> when embedded, else the end of a sentence saying why not.</returns>
    internal static string? Embed(PdfAConversionSession session, PdfObjectId id, PdfDictionary font, HashSet<int>? used, bool usageUnknown)
    {
        var standard = PdfAFontEmbedding.Substitutable(session.Store, font);
        if (standard == StandardFont.None)
        {
            return "no matching font is available to embed.";
        }

        var face = PdfAFontEmbedding.FaceOf(standard);
        return EmbedProgram(session, id, font, standard, BundledFaces.Program(PdfFontResources.For(font), face.Family, face.Bold, face.Italic), used, usageUnknown);
    }

    /// <summary>Checks and embeds a substitute program without changing the font if the program is unusable.</summary>
    /// <param name="session">The conversion.</param>
    /// <param name="id">The font object to replace.</param>
    /// <param name="font">The original font dictionary.</param>
    /// <param name="standard">The standard font whose widths must be preserved.</param>
    /// <param name="bytes">The selected program, or null when unavailable.</param>
    /// <param name="used">The character codes shown visibly.</param>
    /// <param name="usageUnknown">Whether any code in the declared range might be used.</param>
    /// <returns>A refusal reason, or null on success.</returns>
    internal static string? EmbedProgram(PdfAConversionSession session, PdfObjectId id, PdfDictionary font, StandardFont standard, byte[]? bytes, HashSet<int>? used, bool usageUnknown)
    {
        if (bytes is null || !TrueTypeProgram.TryParse(bytes, out var program))
        {
            return "the matching open font in the library is damaged.";
        }

        var plan = PdfAConversionGlyphPlan.Build(font, standard, program, used, usageUnknown);
        if (plan.Problem is { } problem)
        {
            return problem;
        }

        if (plan.Glyphs.Count == 0)
        {
            return null;
        }

        using var glyphs = new CodeBitSet(true);
        _ = glyphs.Add(0);
        foreach (var glyph in plan.Glyphs.Values)
        {
            _ = glyphs.Add(glyph);
        }

        if (TrueTypeSubsetter.SubsetWithCmap(bytes, glyphs, PdfAConversionCmap.Write(plan.Glyphs), session.CancellationToken) is not { } subset)
        {
            return "the matching open font could not be prepared.";
        }

        var face = PdfAFontEmbedding.FaceOf(standard);
        var name = PdfAConversionFontWriter.SubsetName(BundledFaces.ResourceName(face.Family, face.Bold, face.Italic), plan.Glyphs);
        PdfAConversionFontWriter.Write(session.Store, id, new(name, face, standard, program, subset, plan));
        return null;
    }
}
