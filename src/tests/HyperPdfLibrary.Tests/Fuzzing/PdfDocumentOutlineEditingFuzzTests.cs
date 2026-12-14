// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bookmark edits against the serialized outline's order, counts and sibling links.</summary>
public sealed class PdfDocumentOutlineEditingFuzzTests
{
    /// <summary>The first extra object in the one-page fixture.</summary>
    private const int StructureElementNumber = 4;

    /// <summary>Samples of bookmark edits to run.</summary>
    private const int Samples = 32;

    /// <summary>Moving, renaming and removing an inserted child preserves both parents' links and undo restores the tree.</summary>
    /// <returns>The sampled edits.</returns>
    [Test]
    public Task EditsMaintainSiblingOrderAndCounts() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (suffix, open, prepend) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var title = suffix.ToString(CultureInfo.InvariantCulture);
                var leaf = new PdfBookmarkSpec(title, PdfBookmarkTarget.Nowhere);
                var chapter = leaf with { Title = "chapter", Children = [leaf, leaf], IsOpen = open };
                var root = await PdfDocumentOutlineEditing.AddBookmarkAsync(doc, default, -1, chapter, token);
                var other = PdfDocumentOutlineEditing.AddBookmark(doc, default, leaf);
                var added = PdfDocumentOutlineEditing.AddBookmark(doc, root, prepend ? 0 : 1, leaf);
                var batch = await PdfDocumentOutlineEditing.AddBookmarksAsync(doc, other, 0, [leaf, chapter], token);
                await Assert.That(await PdfDocumentOutlineEditing.AddBookmarksAsync(doc, root, -1, [], token)).IsEmpty();
                PdfDocumentOutlineEditing.MoveBookmark(doc, added, other, 1);
                await PdfDocumentOutlineEditing.MoveBookmarkAsync(doc, added, root, 0, token);
                PdfDocumentOutlineEditing.RenameBookmark(doc, added, "moving");
                await PdfDocumentOutlineEditing.RenameBookmarkAsync(doc, added, title, token);
                PdfDocumentOutlineEditing.SetBookmarkOpen(doc, root, false);
                await PdfDocumentOutlineEditing.SetBookmarkOpenAsync(doc, root, true, token);
                PdfDocumentOutlineEditing.SetBookmarkOpen(doc, added, open);
                await Assert.That(PdfDocumentNavigation.GetOutline(doc)[0].Children[0].Id).IsEqualTo(added);
                await Assert.That(PdfDocumentNavigation.GetOutline(doc)[0].Children[0].Title).IsEqualTo(title);
                await Assert.That(OutlineInvariants.Check(doc)).IsEmpty();
                var before = OutlineInvariants.Describe(doc);
                PdfDocumentOutlineEditing.RemoveBookmark(doc, batch[0]);
                await PdfDocumentOutlineEditing.RemoveBookmarkAsync(doc, root, token);
                await Assert.That(OutlineInvariants.Check(doc)).IsEmpty();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(OutlineInvariants.Describe(doc)).IsEqualTo(before);
            },
            iter: Samples);

    /// <summary>Targets, styles and structure links can be written and removed without altering the outline counts.</summary>
    /// <returns>The sampled edits.</returns>
    [Test]
    public Task PropertiesRoundTripThroughOutlineDictionaries() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).SampleAsync(
            static async (red, green, blue, emphatic) =>
            {
                using var doc = StructureDocuments.Open(string.Empty, "<< /Type /StructElem /S /P >>");
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var target = PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0));
                var element = new PdfObjectId(StructureElementNumber, 0);
                var style = new PdfBookmarkStyle(red ? 1 : 0, green ? 1 : 0, blue ? 1 : 0, emphatic, !emphatic);
                var id = PdfDocumentOutlineEditing.AddBookmark(doc, default, new("topic", target) { StructureElement = element });
                PdfDocumentOutlineEditing.SetBookmarkTarget(doc, id, PdfBookmarkTarget.Nowhere);
                await PdfDocumentOutlineEditing.SetBookmarkTargetAsync(doc, id, target, token);
                PdfDocumentOutlineEditing.SetBookmarkStyle(doc, id, null);
                await PdfDocumentOutlineEditing.SetBookmarkStyleAsync(doc, id, style, token);
                var item = PdfDocumentNavigation.GetOutline(doc).Single();
                await Assert.That(item.Style).IsEqualTo(style);
                await Assert.That(item.Action.Value).IsTypeOf<GoToAction>();
                PdfDocumentOutlineEditing.SetBookmarkStructureElement(doc, id, default);
                await Assert.That(StoreReading.GetObject(doc.Objects, id).AsDictionary()!.GetRaw(KnownName.SE).IsNull).IsTrue();
                PdfDocumentOutlineEditing.SetBookmarkStructureElement(doc, id, element);
                await Assert.That(StoreReading.GetObject(doc.Objects, id).AsDictionary()!.GetRaw(KnownName.SE).AsReference()).IsEqualTo(element);
                await Assert.That(await PdfDocumentOutlineEditing.RepairBookmarkCountsAsync(doc, token)).IsEqualTo(0);
            },
            iter: Samples);

    /// <summary>Batch insertion keeps the supplied order and writes the counts without needing a repair.</summary>
    [Test]
    public void SynchronousBatchMaintainsOrder() =>
        Gen.Byte.Sample(static value =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var first = new PdfBookmarkSpec(value.ToString(CultureInfo.InvariantCulture), PdfBookmarkTarget.Nowhere);
            var ids = PdfDocumentOutlineEditing.AddBookmarks(doc, default, 0, [first, first with { Title = "second" }], budget.Token);
            return PdfDocumentNavigation.GetOutline(doc).Select(static item => item.Id).SequenceEqual(ids)
                && PdfDocumentOutlineEditing.RepairBookmarkCounts(doc, budget.Token) == 0;
        });
}
