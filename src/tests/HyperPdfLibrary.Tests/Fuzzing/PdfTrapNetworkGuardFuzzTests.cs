// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which trap networks a save updates, and that the update leaves nothing more to do.</summary>
public sealed class PdfTrapNetworkGuardFuzzTests
{
    /// <summary>The generated combinations of file, edit and save.</summary>
    private const int Samples = 64;

    /// <summary>The shape whose networks are newer than the page.</summary>
    private const int Newer = 2;

    /// <summary>What the caller changed before saving.</summary>
    private enum Change
    {
        /// <summary>No change.</summary>
        None = 0,

        /// <summary>An object no page uses.</summary>
        Unrelated = 1,

        /// <summary>The first page's content.</summary>
        Content = 2,
    }

    /// <summary>A whole file save checks every network, an update only those on changed pages, and a second pass finds none.</summary>
    [Test]
    public void UpdatingTwiceChangesNothingMore() =>
        Gen.Select(Gen.Int[0, 3], Gen.Enum<Change>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (shape, change, wholeFile, joined, reportRequested) =>
            {
                using var document = PdfDocumentReader.Open(Build(shape), null);
                var store = document.Objects;
                Apply(store, change);
                using var outer = joined ? StoreTransactions.BeginTransaction(store, "Save") : null;
                var undo = StoreTransactions.GetHistory(store).UndoCount;
                var report = reportRequested ? new PdfSaveReport() : null;
                PdfTrapNetworkGuard.Apply(store, wholeFile, report, CancellationToken.None);
                var updated = report?.TrapNetworks.Count ?? 0;
                var recorded = StoreTransactions.GetHistory(store).UndoCount - undo;
                var looked = wholeFile || change != Change.None;
                var again = new PdfSaveReport();
                PdfTrapNetworkGuard.Apply(store, wholeFile, again, CancellationToken.None);
                return (looked || updated == 0) && (joined ? recorded == 0 : recorded <= 1) && again.TrapNetworks.Count == 0 && outer is not { IsOpen: false };
            },
            iter: Samples);

    /// <summary>A file without trap networks is left alone.</summary>
    [Test]
    public void FilesWithoutNetworksStayAsTheyAre() =>
        Gen.Select(Gen.Enum<Change>(), Gen.Bool).Sample(static (change, wholeFile) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            Apply(document.Objects, change);
            var report = new PdfSaveReport();
            PdfTrapNetworkGuard.Apply(document.Objects, wholeFile, report, CancellationToken.None);
            return report.TrapNetworks.Count == 0;
        });

    /// <summary>Builds a file with networks that are current, stale or doubled.</summary>
    /// <param name="shape">Which of the files.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int shape) => TrapNetworkPdf.Build(shape switch
    {
        0 => TrapNetworkPdf.Versioned,
        1 => TrapNetworkPdf.Dated("D:20190101000000Z"),
        Newer => TrapNetworkPdf.Dated("D:20990101000000Z"),
        _ => TrapNetworkPdf.Versioned with { TwoNetworks = true },
    });

    /// <summary>Makes the caller's change.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="change">The change.</param>
    private static void Apply(PdfObjectStore store, Change change)
    {
        if (change == Change.Unrelated)
        {
            _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
        }
        else if (change == Change.Content)
        {
            StoreEditing.Replace(store, new(TrapNetworkPdf.ContentObject, 0), PdfValue.FromStream(new(new(store, 0), "q Q"u8.ToArray())));
        }
    }
}
