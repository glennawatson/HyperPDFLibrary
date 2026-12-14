// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ordered name-tree edits against the set of requested page destinations.</summary>
public sealed class PdfDocumentNameTreesFuzzTests
{
    /// <summary>The destination's top coordinate follows the page reference and fit mode.</summary>
    private const int Top = 2;

    /// <summary>The number of balanced trees built by this property.</summary>
    private const int Samples = 16;

    /// <summary>Batch edits keep the last duplicate. Rebalancing, replacing and removing keys preserve all the other destinations.</summary>
    /// <returns>The generated edits.</returns>
    [Test]
    public Task BalancedTreesKeepTheLastValueForEachName() =>
        Gen.Select(Gen.Int[0, PdfTreeEditing.MaxNodeEntries], Gen.Bool).SampleAsync(
            static async (extra, asynchronous) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                const PdfNameTreeKind kind = PdfNameTreeKind.Destinations;
                var count = PdfTreeEditing.MaxNodeEntries + extra + 1;
                var page = PdfValue.FromReference(PdfDocumentPages.GetPage(doc, 0).Id);
                var entries = new List<PdfNameTreeEntry>();
                for (var i = count; i > 0; i--)
                {
                    entries.Add(new(Key(i), Destination(doc.Objects, page, i)));
                }

                entries.Add(new(Key(count), Destination(doc.Objects, page, -1)));
                await PdfDocumentNameTrees.SetEntriesAsync(doc, kind, entries, budget.Token);
                if (asynchronous)
                {
                    await PdfDocumentNameTrees.SetEntryAsync(doc, kind, Key(0), Destination(doc.Objects, page, 0), budget.Token);
                }
                else
                {
                    PdfDocumentNameTrees.SetEntry(doc, kind, Key(0), Destination(doc.Objects, page, 0));
                }

                await PdfDocumentNameTrees.RebalanceAsync(doc, kind, budget.Token);
                var read = PdfDocumentNameTrees.GetEntries(doc, kind);
                await Assert.That(read.Count).IsEqualTo(count + 1);
                for (var i = 0; i < read.Count; i++)
                {
                    await Assert.That(read[i].Name).IsEqualTo(Key(i));
                    await Assert.That(read[i].Value.AsArray()!.Get(Top).AsInt32()).IsEqualTo(i == count ? -1 : i);
                }

                foreach (var entry in read)
                {
                    var removed = asynchronous ? await PdfDocumentNameTrees.RemoveEntryAsync(doc, kind, entry.Name, budget.Token) : PdfDocumentNameTrees.RemoveEntry(doc, kind, entry.Name);
                    await Assert.That(removed).IsTrue();
                }

                await Assert.That(PdfDocumentNameTrees.RemoveEntry(doc, kind, Key(0))).IsFalse();
                await Assert.That(PdfDocumentNameTrees.GetEntries(doc, kind)).IsEmpty();
            },
            iter: Samples);

    /// <summary>A batch with a duplicate preserves its last value through a second rebuild and an in-place replacement.</summary>
    [Test]
    public void SingleLeafKeepsTheLastDestination() =>
        Gen.Byte.Sample(static top =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            const PdfNameTreeKind kind = PdfNameTreeKind.Destinations;
            var page = PdfValue.FromReference(PdfDocumentPages.GetPage(doc, 0).Id);
            PdfDocumentNameTrees.SetEntries(doc, kind, [new("chapter", Destination(doc.Objects, page, 0)), new("chapter", Destination(doc.Objects, page, top))], budget.Token);
            PdfDocumentNameTrees.Rebalance(doc, kind, budget.Token);
            var before = PdfDocumentNameTrees.GetEntries(doc, kind).Single();
            PdfDocumentNameTrees.SetEntry(doc, kind, before.Name, Destination(doc.Objects, page, top + 1));
            return before.Value.AsArray()!.Get(Top).AsInt32() == top && PdfDocumentNameTrees.GetEntries(doc, kind).Single().Value.AsArray()!.Get(Top).AsInt32() == top + 1;
        });

    /// <summary>Cancellation and invalid tree kinds are reported even before the catalog has a names dictionary.</summary>
    /// <returns>The generated cancellation assertions.</returns>
    [Test]
    public Task AbsentTreesStillValidateTheRequest() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(Enum.GetValues<PdfNameTreeKind>()))).SampleAsync(
            static async kind =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var cancelled = new CancellationToken(true);
                await Assert.That(async () => await PdfDocumentNameTrees.SetEntryAsync(doc, kind, "x", default, cancelled)).Throws<OperationCanceledException>();
                await Assert.That(async () => await PdfDocumentNameTrees.RemoveEntryAsync(doc, kind, "x", cancelled)).Throws<OperationCanceledException>();
                await Assert.That(() => PdfDocumentNameTrees.GetEntries(doc, (PdfNameTreeKind)(-1))).Throws<ArgumentOutOfRangeException>();
                await Assert.That(PdfDocumentNameTrees.GetEntries(doc, kind)).IsEmpty();
                await Assert.That(PdfDocumentEditing.GetHistory(doc).UndoCount).IsEqualTo(0);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Gets an ASCII key whose byte order equals the integer order.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The key.</returns>
    private static string Key(int index) => index.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>Makes a destination that fits a page horizontally at the chosen top coordinate.</summary>
    /// <param name="store">The store.</param>
    /// <param name="page">The page reference.</param>
    /// <param name="top">The top coordinate.</param>
    /// <returns>The destination array.</returns>
    private static PdfValue Destination(PdfObjectStore store, PdfValue page, int top) =>
        PdfValue.FromArray(new(store, [page, PdfValue.FromName(KnownName.FitH), PdfValue.FromInteger(top)]));
}
