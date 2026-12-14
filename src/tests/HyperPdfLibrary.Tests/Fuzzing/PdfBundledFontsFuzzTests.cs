// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the public bundled-font factories and the order of their fallback fonts.</summary>
public sealed class PdfBundledFontsFuzzTests
{
    /// <summary>Opening an owned file and selecting a shared face return the same metrics and PostScript name.</summary>
    [Test]
    public void OpenedFontsMatchFiles() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(
        static (seed, bold, italic) =>
        {
            var services = ManagedTestRegistration.CreateServices();
            var families = Enum.GetValues<PdfBundledFontFamily>();
            var family = families[seed % families.Length];
            var shared = PdfBundledFonts.Open(services, family, bold, italic);
            var direct = PdfBundledFonts.Open(family, bold, italic);
            var bytes = PdfBundledFonts.GetFontFile(family, bold, italic);
            if (bytes is null || PdfBundledFonts.OpenProgram(null).Refusal is null || !shared.IsEmbeddable || !direct.IsEmbeddable
                || !ReferenceEquals(shared, PdfBundledFonts.Open(services, family, bold, italic)))
            {
                return false;
            }

            var file = PdfFontSource.Open(bytes);
            var source = PdfBundledFonts.OpenOrThrow(family, bold, italic);
            if (!file.IsEmbeddable || shared.Source.GlyphCount != file.Source.GlyphCount || shared.Source.PostScriptName != source.PostScriptName
                || source.UnitsPerEm != direct.Source.UnitsPerEm)
            {
                return false;
            }

            var fallback = PdfBundledFonts.OpenDefaultFallbacks(services);
            var detached = PdfBundledFonts.OpenDefaultFallbacks();
            PdfBundledFontFamily[] order = [PdfBundledFontFamily.Symbol, PdfBundledFontFamily.Dingbats, PdfBundledFontFamily.Emoji];
            return fallback.Count == order.Length && fallback.Select(static f => f.PostScriptName).SequenceEqual(detached.Select(static f => f.PostScriptName))
                && order.Select(f => PdfBundledFonts.Open(services, f, false, false).Source).SequenceEqual(fallback);
        },
        iter: sizeof(uint));
}
