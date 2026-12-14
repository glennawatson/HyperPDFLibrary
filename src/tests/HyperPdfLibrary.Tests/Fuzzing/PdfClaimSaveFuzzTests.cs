// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.PdfUa;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Saves files with and without a PDF/A claim through every writer and checks the claim each output makes.</summary>
public sealed class PdfClaimSaveFuzzTests
{
    /// <summary>The number of generated claims and titles.</summary>
    private const int Samples = 16;

    /// <summary>A PDF/A part named with a conformance letter it does not have.</summary>
    private const int UnknownPart = 2;

    /// <summary>The longest generated title.</summary>
    private const int TitleLength = 8;

    /// <summary>More pages than one object stream holds.</summary>
    private const int ManyPages = 120;

    /// <summary>The number of samples of the slower checks.</summary>
    private const int SlowSamples = 8;

    /// <summary>What the source claims, and whether it meets it.</summary>
    private enum Claimed
    {
        /// <summary>No claim.</summary>
        Nothing = 0,

        /// <summary>A claim the file meets.</summary>
        Met = 1,

        /// <summary>A claim the save can repair.</summary>
        Repairable = 2,

        /// <summary>A claim the save must remove.</summary>
        Unrepairable = 3,

        /// <summary>A claim to a level that does not exist.</summary>
        Unknown = 4,
    }

    /// <summary>The save entry points.</summary>
    private enum Writer
    {
        /// <summary>The compact writer into a pooled buffer.</summary>
        CompactBuffer = 0,

        /// <summary>The compact writer into a stream.</summary>
        CompactStream = 1,

        /// <summary>The compact writer's asynchronous save.</summary>
        CompactAsync = 2,

        /// <summary>The incremental writer into a pooled buffer.</summary>
        IncrementalBuffer = 3,

        /// <summary>The incremental writer into a stream.</summary>
        IncrementalStream = 4,

        /// <summary>The incremental writer's asynchronous save.</summary>
        IncrementalAsync = 5,

        /// <summary>The linearized writer.</summary>
        Linearized = 6,

        /// <summary>The linearized writer's asynchronous save.</summary>
        LinearizedAsync = 7,
    }

    /// <summary>A claim survives a save only when the written file meets it, through every writer and source.</summary>
    /// <param name="cancellationToken">Cancels the saves.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OutputsClaimOnlyWhatTheyMeet(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(Enum.GetValues<Claimed>())), Gen.String[1, TitleLength])).SampleAsync(
            async (claim, title) =>
            {
                foreach (var writer in Enum.GetValues<Writer>())
                {
                    await CheckSave(new(claim, writer, null, false), cancellationToken);
                    await CheckSave(new(claim, writer, title, true), cancellationToken);
                }
            },
            iter: Samples);

    /// <summary>A save with more objects than one object stream holds keeps every page.</summary>
    [Test]
    public void ManyObjectsFillSeveralObjectStreams() =>
        Gen.Int[ManyPages, ManyPages + ManyPages].Sample(
            static pages =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(pages), null);
                using var reopened = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                return reopened.PageCount == pages;
            },
            iter: SlowSamples);

    /// <summary>A refused asynchronous save writes nothing and names why, whichever writer refused it.</summary>
    /// <param name="cancellationToken">Cancels the saves.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task RefusedSavesWriteNothing(CancellationToken cancellationToken) =>
        Gen.Bool.SampleAsync(
            async reportRequested =>
            {
                foreach (var writer in new[] { Writer.CompactAsync, Writer.IncrementalAsync, Writer.LinearizedAsync })
                {
                    using var document = PdfDocumentReader.Open(PdfUaClaimGuardTests.CreateClaimed(), null);
                    PdfUaClaimGuardTests.AddAnnotation(document, null);
                    var report = reportRequested ? new PdfSaveReport { UnmetUaClaim = PdfUaUnmetClaimAction.Refuse } : null;
                    await using var output = new MemoryStream();
                    await Assert.That(await IsRefused(document, writer, output, report, cancellationToken)).IsTrue();
                    await Assert.That(output.Length).IsEqualTo(0);
                }
            },
            iter: SlowSamples);

    /// <summary>Linearizing inside an open transaction keeps the transaction open for its owner.</summary>
    [Test]
    public void LinearizingJoinsAnOpenTransaction() =>
        Gen.Bool.Sample(
            static edited =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                using var transaction = PdfDocumentEditing.BeginEdit(document, "Save");
                if (edited)
                {
                    _ = transaction.Add(PdfValue.FromInteger(1));
                }

                return PdfLinearizedWriter.Save(document).Length > 0 && transaction.IsOpen;
            },
            iter: SlowSamples);

    /// <summary>A refused stream save writes nothing.</summary>
    [Test]
    public void RefusedStreamSavesWriteNothing() =>
        Gen.Bool.Sample(
            static reportRequested =>
            {
                using var document = PdfDocumentReader.Open(PdfUaClaimGuardTests.CreateClaimed(), null);
                PdfUaClaimGuardTests.AddAnnotation(document, null);
                using var output = new MemoryStream();
                try
                {
                    PdfIncrementalWriter.Save(document.Objects, output, reportRequested ? new() : null);
                    return false;
                }
                catch (PdfException)
                {
                    return output.Length == 0;
                }
            },
            iter: SlowSamples);

    /// <summary>Saves one file through one writer and checks the claim the output makes.</summary>
    /// <param name="run">What to save and how.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>The assertions.</returns>
    private static async Task CheckSave(Run run, CancellationToken cancellationToken)
    {
        var claim = run.Claim;
        var writer = run.Writer;
        using PdfByteSource source = run.Deferred ? new PdfPrefetcherFuzzTests.DeferredSource(Create(claim)) : new MemoryPdfByteSource(Create(claim));
        using var document = await PdfDocumentReader.OpenWithAsync(source, false, new(), cancellationToken, cancellationToken);
        if (run.Title is { } title)
        {
            PdfDocumentMetadataEditing.SetMetadata(document, new() { Title = title });
        }

        var report = new PdfSaveReport();
        var saved = await Save(document, writer, report, cancellationToken);
        using var reopened = PdfDocumentReader.Open(saved, null);
        var unchanged = KeepsOriginalBytes(run);
        await Assert.That(reopened.PageCount).IsEqualTo(1);
        await Assert.That(PdfAValidator.ClaimedLevel(reopened) == PdfALevel.PdfA2B).IsEqualTo(ClaimsAfter(claim, unchanged));
        await Assert.That(report.Claim?.Removed == true).IsEqualTo(!unchanged && claim == Claimed.Unrepairable && ReportsClaim(writer));
    }

    /// <summary>Saves through an asynchronous writer and says whether it refused.</summary>
    /// <param name="document">The document.</param>
    /// <param name="writer">The writer.</param>
    /// <param name="output">The destination.</param>
    /// <param name="report">The report, or null.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the save was refused.</returns>
    private static async Task<bool> IsRefused(PdfDocument document, Writer writer, Stream output, PdfSaveReport? report, CancellationToken cancellationToken)
    {
        try
        {
            if (writer == Writer.CompactAsync)
            {
                await PdfCompactWriter.SaveAsync(document.Objects, PdfCompactOptions.Default, output, report, cancellationToken);
            }
            else if (writer == Writer.IncrementalAsync)
            {
                await PdfIncrementalWriter.SaveAsync(document.Objects, output, report, cancellationToken);
            }
            else
            {
                await PdfLinearizedWriter.SaveAsync(document, output, report, cancellationToken);
            }

            return false;
        }
        catch (PdfException)
        {
            return true;
        }
    }

    /// <summary>Gets whether a save writes the original bytes, which an update of an unchanged file does.</summary>
    /// <param name="run">The save.</param>
    /// <returns>Whether it does.</returns>
    private static bool KeepsOriginalBytes(Run run) =>
        run.Title is null && run.Writer is Writer.IncrementalBuffer or Writer.IncrementalStream or Writer.IncrementalAsync;

    /// <summary>Gets whether the written file still claims PDF/A.</summary>
    /// <param name="claim">What the source claimed.</param>
    /// <param name="unchanged">Whether the original bytes were written.</param>
    /// <returns>Whether it does.</returns>
    private static bool ClaimsAfter(Claimed claim, bool unchanged) =>
        claim is Claimed.Met or Claimed.Repairable || (unchanged && claim == Claimed.Unrepairable);

    /// <summary>Gets whether a writer passes the claim check to the report it was given.</summary>
    /// <param name="writer">The writer.</param>
    /// <returns>Whether it does.</returns>
    private static bool ReportsClaim(Writer writer) => writer is not (Writer.CompactBuffer or Writer.IncrementalBuffer or Writer.Linearized);

    /// <summary>Builds a source with one kind of claim.</summary>
    /// <param name="claim">The claim.</param>
    /// <returns>The file.</returns>
    private static byte[] Create(Claimed claim) => claim switch
    {
        Claimed.Nothing => TestPdf.Create(1),
        Claimed.Met => Repair(PdfAClaimGuardTests.RepairablePdfA2B()),
        Claimed.Repairable => PdfAClaimGuardTests.RepairablePdfA2B(),
        Claimed.Unrepairable => TestPdf.CreateWithUnrepairablePdfAClaim(),
        _ => UnknownLevel(),
    };

    /// <summary>Builds a page that claims a conformance level the standard does not define.</summary>
    /// <returns>The file.</returns>
    private static byte[] UnknownLevel()
    {
        var pdf = ConformancePdf.Page();
        ConformancePdf.Claim(pdf, UnknownPart, "Z", null);
        return pdf.ToBytes();
    }

    /// <summary>Saves a file once so it meets its claim.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The repaired file.</returns>
    private static byte[] Repair(byte[] file)
    {
        using var document = PdfDocumentReader.Open(file, null);
        return PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default);
    }

    /// <summary>Saves through one entry point.</summary>
    /// <param name="document">The document.</param>
    /// <param name="writer">The entry point.</param>
    /// <param name="report">Receives what the entry point reports, when it takes a report.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>The written file.</returns>
    private static async Task<byte[]> Save(PdfDocument document, Writer writer, PdfSaveReport report, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        switch (writer)
        {
            case Writer.CompactBuffer:
                {
                    return PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default);
                }

            case Writer.CompactStream:
                {
                    PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default, output, report);
                    break;
                }

            case Writer.CompactAsync:
                {
                    await PdfCompactWriter.SaveAsync(document.Objects, PdfCompactOptions.Default, output, report, cancellationToken);
                    break;
                }

            case Writer.IncrementalBuffer:
                {
                    return PdfIncrementalWriter.Save(document.Objects);
                }

            case Writer.IncrementalStream:
                {
                    PdfIncrementalWriter.Save(document.Objects, output, report);
                    break;
                }

            case Writer.IncrementalAsync:
                {
                    await PdfIncrementalWriter.SaveAsync(document.Objects, output, report, cancellationToken);
                    break;
                }

            case Writer.Linearized:
                {
                    return PdfLinearizedWriter.Save(document);
                }

            default:
                {
                    await PdfLinearizedWriter.SaveAsync(document, output, report, cancellationToken);
                    break;
                }
        }

        return output.ToArray();
    }

    /// <summary>One save to check.</summary>
    /// <param name="Claim">What the source claims.</param>
    /// <param name="Writer">The entry point.</param>
    /// <param name="Title">A new title to set before saving, or null to leave the file unchanged.</param>
    /// <param name="Deferred">Whether the source reads on demand.</param>
    private sealed record Run(Claimed Claim, Writer Writer, string? Title, bool Deferred);
}
