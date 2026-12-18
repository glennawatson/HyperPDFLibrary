// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Composes generated documents that use every block, inline and setting, and checks that the plan, the written file and the
/// form fields agree.
/// </summary>
public sealed class CompositionDocumentFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 3000;

    /// <summary>The number of documents to compose.</summary>
    private const int Samples = 600;

    /// <summary>The planned layout matches the composed file, strict mode agrees with the notes and named form controls become fields.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PlannedComposedAndReopenedDocumentsAgree(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).SampleAsync(
            async tape =>
            {
                try
                {
                    return await AgreesAsync(tape, cancellationToken);
                }
                catch (InvalidOperationException error) when (RandomComposition.IsRefusal(error))
                {
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Plans, composes and reopens one document.</summary>
    /// <param name="tape">The document's tape.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when the plan, the file and strict mode agree.</returns>
    private static async Task<bool> AgreesAsync(byte[] tape, CancellationToken cancellationToken)
    {
        var plan = RandomComposition.Create(tape);
        var planned = PdfComposer.Plan(plan.Creator, plan.Composition, plan.Options, cancellationToken);
        var built = RandomComposition.Create(tape);
        var prior = built.Creator.PageCount;
        var report = await PdfComposer.ComposeAsync(built.Creator, built.Composition, built.Options, cancellationToken);
        if (!TryWrite(built.Creator, out var bytes))
        {
            return true;
        }

        using var read = PdfDocumentReader.Open(bytes, null);
        var fields = PdfComposer.AddFormFields(read, report, cancellationToken);
        return planned.PageCount == report.PageCount
            && new PdfCompositionException(planned).Message.Length > 0
            && new PdfCompositionException(new PdfComposeReport(planned.PageCount, [])).Message.Length > 0
            && read.PageCount == report.PageCount + prior
            && planned.Diagnostics.Count <= report.Diagnostics.Count
            && fields.Length == report.FormWidgets.Select(static w => w.Field.Name).Distinct(StringComparer.Ordinal).Count()
            && await StrictAgreesAsync(tape, planned, cancellationToken);
    }

    /// <summary>Writes the document into memory, which cannot hold one larger than the output limit.</summary>
    /// <param name="creator">The composed document.</param>
    /// <param name="bytes">Receives the file when it fits.</param>
    /// <returns><see langword="false"/> when the document is larger than memory output allows, which this test does not check.</returns>
    private static bool TryWrite(PdfDocumentCreator creator, out byte[] bytes)
    {
        try
        {
            bytes = creator.ToArray();
            return true;
        }
        catch (InvalidDataException)
        {
            bytes = [];
            return false;
        }
    }

    /// <summary>A strict composition fails exactly when a note is at least as serious as the strict severity, and adds nothing when it fails.</summary>
    /// <param name="tape">The document's tape.</param>
    /// <param name="planned">The plan's report.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when strictness agrees with the notes.</returns>
    private static async Task<bool> StrictAgreesAsync(byte[] tape, PdfComposeReport planned, CancellationToken cancellationToken)
    {
        var strict = RandomComposition.Create(tape);
        var serious = planned.Diagnostics.Any(d => d.Severity >= strict.Options.StrictSeverity);
        var prior = strict.Creator.PageCount;
        try
        {
            var report = await PdfComposer.ComposeAsync(strict.Creator, strict.Composition, strict.Options with { Strict = true }, cancellationToken);
            return !serious && report.PageCount + prior == strict.Creator.PageCount;
        }
        catch (PdfCompositionException exception)
        {
            return serious && strict.Creator.PageCount == prior && exception.Report.PageCount == planned.PageCount && exception.Message.Length > 0;
        }
    }
}
