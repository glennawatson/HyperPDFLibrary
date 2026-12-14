// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that deleting pages leaves named destinations and outline links pointing only to surviving pages.</summary>
public sealed class PdfDocumentPruningFuzzTests
{
    /// <summary>The first outline node.</summary>
    private const int First = 6;

    /// <summary>The number of visible entries when the outline is open.</summary>
    private const int ExpandedCount = 3;

    /// <summary>The two pages inherit their boxes from the same page tree root.</summary>
    private const string Page = "<< /Type /Page /Parent 2 0 R >>";

    /// <summary>A parent loses its destination but keeps its children; deleting one child updates its sibling and visible count.</summary>
    [Test]
    public void PrunedOutlineEntriesKeepValidSiblingLinks() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (closed, action, first) =>
        {
            var go = action ? "/A << /S /GoTo /D (gone) >>" : "/Dest /gone";
            const string keep = "/Dest [4 0 R /Fit]";
            var bytes = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R /Dests << /gone << /D [3 0 R /Fit] >> >> /Names << /Dests << /Names [(gone) [3 0 R /Fit]] >> >> >>",
                "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 10 10] >>",
                Page,
                Page,
                $"<< /Type /Outlines /Count {(closed ? 1 : ExpandedCount)} /First 6 0 R /Last 6 0 R >>",
                $"<< /Title (Parent) /Parent 5 0 R /First 7 0 R /Last 8 0 R /Count {(closed ? "-2" : "2")} {go} >>",
                $"<< /Title (A) /Parent 6 0 R /Next 8 0 R {(first ? go : keep)} >>",
                $"<< /Title (B) /Parent 6 0 R /Prev 7 0 R {(first ? keep : go)} >>");
            using var doc = PdfDocumentReader.Open(bytes, null);
            PdfDocumentPageOperations.DeletePages(doc, [0]);
            var parent = StoreReading.GetDictionary(doc.Objects, new(First, 0))!;
            var child = parent.GetDictionary(KnownName.First)!;
            return !parent.ContainsKey(KnownName.A) && !parent.ContainsKey(KnownName.Dest) && parent.GetInt32(KnownName.Count) == (closed ? -1 : 1)
                && parent.GetRaw(KnownName.First).AsReference() == parent.GetRaw(KnownName.Last).AsReference()
                && !child.ContainsKey(KnownName.Prev) && !child.ContainsKey(KnownName.Next) && child.GetText(KnownName.Title) == (first ? "B" : "A");
        });

    /// <summary>Direct and indirect name-tree children both lose dangling entries, and their search limits follow the remaining keys.</summary>
    [Test]
    public void NestedDestinationsLoseDeletedPagesAndKeepOtherNames() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (direct, namesRef, oldRef) =>
        {
            const string leaf = "<< /Names [(a) [3 0 R /Fit] (b) << /D [4 0 R /Fit] >>] /Limits [(a) (b)] >>";
            const string legacy = "<< /a [3 0 R /Fit] /b << /D [4 0 R /Fit] >> >>";
            var names = $"<< /Dests << /Kids [{(direct ? leaf : "6 0 R")}] >> >>";
            var bytes = MiniPdf.Build(
                $"<< /Type /Catalog /Pages 2 0 R /Names {(namesRef ? "5 0 R" : names)} /Dests {(oldRef ? "7 0 R" : legacy)} >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 1 1] >>",
                Page,
                Page,
                names,
                leaf,
                legacy);
            using var document = PdfDocumentReader.Open(bytes, null);
            PdfDocumentPageOperations.DeletePages(document, [0]);
            var root = document.Catalog.GetDictionary(KnownName.Names)!.GetDictionary(KnownName.Dests)!;
            var entries = new List<NameTreeEntry>();
            NameTree.EnumerateRaw(root, entries);
            var limits = root.GetArray(KnownName.Kids)?.GetDictionary(0)?.GetArray(KnownName.Limits);
            var key = document.Objects.Names.Intern("b");
            var old = document.Catalog.GetDictionary(KnownName.Dests)!;
            return entries.Count == 1 && entries[0].Key.AsStringBytes().SequenceEqual("b"u8)
                && old.Count == 1 && old.ContainsKey(key) && (limits is null || limits.Get(0).AsStringBytes().SequenceEqual("b"u8));
        });
}
