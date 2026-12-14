// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Redaction;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the actual embedded outlines after redacting text.</summary>
public sealed class FontProgramTrimmerFuzzTests
{
    /// <summary>The number of generated pairs of removed and retained letters.</summary>
    private const int Samples = 32;

    /// <summary>With no affected page fonts, a trim leaves all objects alone.</summary>
    [Test]
    public void UnusedFontDictionariesDoNotRewriteTheStore() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (removed, code) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var original = document.Objects.Size;
                var tally = new RedactionTally();
                if (removed)
                {
                    tally.AddRemovedCode(new(document.Objects), code);
                }

                FontProgramTrimmer.Trim(document, tally, budget.Token);
                return document.Objects.Size == original && tally.ToReport().IsEmpty;
            },
            iter: Samples);

    /// <summary>Only letters that are still shown keep outlines. A letter in both lines must keep its outline.</summary>
    [Test]
    public void TrimRetainsOnlyUsedLetters() =>
        Gen.Select(Gen.OneOf('A', 'B', 'C'), Gen.OneOf('A', 'B', 'C')).Sample(
            static (kept, removed) =>
            {
                var pdf = RedactionFontTests.Build($"BT /F1 20 Tf 20 150 Td ({kept}) Tj 0 -30 Td ({removed}) Tj ET");
                var result = RedactionFontTests.Program(RedactionSamples.Redact(pdf, PdfRedactionOptions.Default, RedactionSamples.SecretLine));
                return RedactionFontTests.HasOutline(result, TestFont.GlyphOf(kept))
                    && RedactionFontTests.HasOutline(result, TestFont.GlyphOf(removed)) == (kept == removed);
            },
            iter: Samples);
}
