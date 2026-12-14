// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that converting pages with different resources either writes a validated PDF/A file or writes nothing.</summary>
public sealed class PdfAConverterFuzzTests
{
    /// <summary>The number of document and level combinations to convert.</summary>
    private const int ConversionSamples = 32;

    /// <summary>Gets one-page files with conversions ranging from simple metadata changes to font substitution or refusal.</summary>
    private static Gen<byte[]> Pages { get; } =
        Gen.OneOf(
            ConversionTestPdf.HelveticaText,
            ConversionTestPdf.InvisibleText,
            ConversionTestPdf.Scripts,
            ConversionTestPdf.Cmyk,
            ConversionTestPdf.Signed,
            ConversionTestPdf.UnusedUndefinedOperatorForm,
            ConversionTestPdf.UndefinedOperatorInCompatibilitySection,
            ConversionTestPdf.UnusedDeepNestingForm,
            ConversionTestPdf.UnusedTransparentGraphicsState,
            ConversionTestPdf.DingbatsFieldWithSavedAppearance).Select(static build => build());

    /// <summary>An unusable root or a missing modify permission prevents writing any bytes. Permission is checked first.</summary>
    [Test]
    public void ProtectedOrUnreadableSourcesDoNotWriteOutput() =>
        Gen.Select(Gen.Bool, Gen.Enum<PdfALevel>()).Sample(static (modifiable, level) =>
        {
            const int modify = 8;
            using var doc = StructureDocuments.Open(string.Empty);
            doc.Objects.Security = PdfSecurityHandler.CreateNew([], 0, default, modifiable ? modify : 0, false, new(doc.Objects));
            doc.Objects.Trailer.Set(KnownName.Root, PdfValue.FromInteger(0));
            using var output = new MemoryStream();
            using var budget = FuzzInputs.Budget();
            var result = PdfAConverter.SaveAsPdfA(doc, level, output, budget.Token);
            return !result.Converted && result.Problems is [var problem] && output.Length == 0
                && problem.Description.Contains(modifiable ? "read completely" : "protected", StringComparison.Ordinal);
        });

    /// <summary>Refusing to break a signature cites the byte range clause only in parts two and three.</summary>
    [Test]
    public void SignatureRefusalCitesOnlyAnApplicableClause() =>
        Gen.Enum<PdfALevel>().Sample(static level =>
        {
            using var document = PdfDocumentReader.Open(ConversionTestPdf.Signed(), null);
            using var output = new MemoryStream();
            using var budget = FuzzInputs.Budget();
            var result = PdfAConverter.SaveAsPdfA(document, level, output, budget.Token);
            var clause = level is >= PdfALevel.PdfA2B and <= PdfALevel.PdfA3A ? "6.4.3" : string.Empty;
            return !result.Converted && output.Length == 0 && result.Problems is [var note] && note.Clause == clause;
        });

    /// <summary>Every failed rule of the final validation becomes a conversion problem. No bytes are released on failure.</summary>
    [Test]
    public void FailedValidationWithholdsTheCandidateFile() =>
        Gen.Enum<PdfALevel>().Sample(static level =>
        {
            var file = ConformancePdf.Page().ToBytes();
            using var doc = PdfDocumentReader.Open(file, null);
            using var budget = FuzzInputs.Budget();
            var report = PdfAValidator.Validate(doc, level, budget.Token);
            var output = PdfAConverter.Validated(new(doc, level, file, budget.Token), file, report);
            return !report.Passed && output.File is null && output.Result.Report == report
                && output.Result.Problems.Select(static p => p.Clause).SequenceEqual(report.Failed.Select(static f => f.Clause));
        });

    /// <summary>Both synchronous paths write only files that pass the requested PDF/A checks.</summary>
    [Test]
    public void OnlyValidatedOutputIsWritten() =>
        Gen.Select(Pages, Gen.Enum<PdfALevel>(), Gen.Bool).Sample(
            static (bytes, level, withToken) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = PdfDocumentReader.Open(bytes, null);
                using var stream = new MemoryStream();
                var result = withToken ? PdfAConverter.SaveAsPdfA(document, level, stream, budget.Token) : PdfAConverter.SaveAsPdfA(document, level, stream);
                return MatchesOutput(result, level, stream);
            },
            iter: ConversionSamples);

    /// <summary>Asynchronous conversion reports the same guarantees about the bytes in the destination.</summary>
    /// <returns>The generated conversions.</returns>
    [Test]
    public Task AsyncConversionWritesOnlyValidatedOutput() =>
        Gen.Select(Pages, Gen.Enum<PdfALevel>()).SampleAsync(
            static async (bytes, level) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = PdfDocumentReader.Open(bytes, null);
                await using var stream = new MemoryStream();
                var result = await PdfAConverter.SaveAsPdfAAsync(document, level, stream, budget.Token);
                await Assert.That(MatchesOutput(result, level, stream)).IsTrue();
            },
            iter: ConversionSamples);

    /// <summary>Verifies the destination independently of the converter's report.</summary>
    /// <param name="result">The converter's outcome.</param>
    /// <param name="level">The requested PDF/A level.</param>
    /// <param name="stream">The destination.</param>
    /// <returns>Whether the bytes match the outcome.</returns>
    private static bool MatchesOutput(PdfAConversionResult result, PdfALevel level, MemoryStream stream)
    {
        if (result.Level != level || !Array.TrueForAll(result.Changes, static note => note.Description.Length > 0))
        {
            return false;
        }

        if (!result.Converted)
        {
            return stream.Length == 0 && Array.TrueForAll(result.Problems, note => note.Specification == PdfALevels.Specification(level) && note.Description.Length > 0);
        }

        using var written = PdfDocumentReader.Open(stream.ToArray(), null);
        return result.Report is { Passed: true } && PdfAValidator.ClaimedLevel(written) == level && PdfAValidator.Validate(written, level).Passed;
    }
}
