// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the structure references left after some, all or none of a paragraph's marked content is removed.</summary>
public sealed class PdfUaStructureReferencesFuzzTests
{
    /// <summary>The maximum number of marked runs generated in a paragraph.</summary>
    private const int MaximumRuns = 8;

    /// <summary>Pruning drops only stale references, whether the kid array is direct or indirect.</summary>
    [Test]
    public void RepairsPreserveReferencesToDrawnContent() =>
        Gen.Select(Gen.Bool.Array[1, MaximumRuns], Gen.Bool, Gen.Bool).Sample(
            static (drawn, indirect, parentTree) =>
            {
                using var document = TaggedTestDocument.Open(Build(drawn, indirect, parentTree));
                using var budget = FuzzInputs.Budget();
                List<PdfUaFinding> findings = [];
                PdfUaStructureReferences.Check(document, findings, budget.Token);
                var stale = Array.Exists(drawn, static value => !value);
                if (findings.Count != (stale ? 1 : 0))
                {
                    return false;
                }

                using var transaction = StoreTransactions.BeginTransaction(document.Objects, "Remove stale content references");
                PdfUaStructureReferences.Repair(document, transaction, budget.Token);
                transaction.Commit();
                using var reopened = TaggedTestDocument.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default));
                findings.Clear();
                PdfUaStructureReferences.Check(reopened, findings, budget.Token);
                var root = PdfDocumentTagged.GetStructureTree(reopened)!.Roots.Single();
                var kept = root.Kids.SelectMany(static kid => kid.Element!.Kids).Select(static kid => kid.Mcid);
                return findings.Count == 0 && kept.SequenceEqual(Enumerable.Range(0, drawn.Length).Where(index => drawn[index]));
            },
            iter: MaximumRuns * MaximumRuns);

    /// <summary>Object references are checked even without a page. Marked content in another stream is outside the page scan.</summary>
    /// <param name="kid">The reference under test.</param>
    /// <param name="page">The expected page, null when the reference should be kept.</param>
    [Test]
    [Arguments("<< /Type /OBJR /Obj 90 0 R >>", -1)]
    [Arguments("<< /Type /OBJR /Obj 3 0 R >>", null)]
    [Arguments("<< /Type /MCR /MCID 0 /Stm 90 0 R >>", null)]
    [Arguments("<< /Type /MCR /MCID 0 /Pg 90 0 R >>", null)]
    [Arguments("<< /Type /MCR /Pg 3 0 R >>", null)]
    [Arguments("<< /Type /MCR /MCID 0 /Pg 3 0 R >>", 0)]
    [Arguments("<< /Type /MCR /MCID 0 >>", 0)]
    public void MissingReferencesIdentifyTheirOwner(string kid, int? page) =>
        Gen.Bool.Sample(
            direct =>
            {
                const string tree = "/StructTreeRoot 4 0 R";
                var element = $"<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K {kid} >>";
                var root = $"<< /Type /StructTreeRoot /K {(direct ? element : "5 0 R")} >>";
                using var document = StructureDocuments.Open(tree, root, element);
                using var budget = FuzzInputs.Budget();
                List<PdfUaFinding> before = [];
                PdfUaStructureReferences.Check(document, before, budget.Token);
                using var edit = StoreTransactions.BeginTransaction(document.Objects, "Remove missing references");
                PdfUaStructureReferences.Repair(document, edit, budget.Token);
                edit.Commit();
                return page is { } owner
                    ? before is [var finding] && finding.PageIndex == owner && finding.Requirement == PdfUaRequirement.StructureReferences
                    : before.Count == 0;
            },
            iter: MaximumRuns);

    /// <summary>A missing reference in the second element can be found only when the search budget reaches the child.</summary>
    [Test]
    public void TraversalStopsAtTheElementLimit() =>
        Gen.Int[0, MaximumRuns].Sample(static limit =>
        {
            using var document = TaggedTestDocument.Open(Build([false], false, false));
            var tree = PdfDocumentTagged.GetStructureTree(document)!;
            using var budget = FuzzInputs.Budget();
            var scan = PdfUaStructureReferences.Start(document, tree, budget.Token);
            try
            {
                return PdfUaStructureReferences.FindMissingReferences(scan, limit) == (limit > 1);
            }
            finally
            {
                PdfUaStructureReferences.Finish(scan);
            }
        });

    /// <summary>A snapshot may still describe a dangling reference after the catalog's structure root has been removed in the current transaction.</summary>
    [Test]
    public void RepairDoesNotRecreateARemovedParentTree() =>
        Gen.Bool.Sample(static parentTree =>
        {
            using var document = TaggedTestDocument.Open(Build([false], false, parentTree));
            using var budget = FuzzInputs.Budget();
            var scan = PdfUaStructureReferences.Start(document, PdfDocumentTagged.GetStructureTree(document)!, budget.Token);
            _ = PdfUaStructureReferences.FindMissingReferences(scan, MaximumRuns);
            var catalog = document.Catalog.Clone();
            _ = catalog.Remove(KnownName.StructTreeRoot);
            using (var removal = StoreTransactions.BeginTransaction(document.Objects, "Remove the structure root"))
            {
                removal.Replace(document.Objects.Trailer.GetRaw(KnownName.Root).AsReference(), PdfValue.FromDictionary(catalog));
                removal.Commit();
            }

            using var edit = StoreTransactions.BeginTransaction(document.Objects, "Finish the reference scan");
            PdfUaStructureReferences.Write(scan, edit);
            PdfUaStructureReferences.Finish(scan);
            edit.Commit();
            return !document.Catalog.ContainsKey(KnownName.StructTreeRoot);
        });

    /// <summary>A finished scan releases its page data, retains only small sets, and cannot refill a disposed document's cache.</summary>
    [Test]
    public void ClosedDocumentsDropLeasedCollections() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (closed, oversized, full) =>
            {
                const int retentionLimit = 1 << 12;
                var document = TaggedTestDocument.Open(Build([true], false, false));
                var tree = PdfDocumentTagged.GetStructureTree(document)!;
                using var budget = FuzzInputs.Budget();
                var scan = PdfUaStructureReferences.Start(document, tree, budget.Token);
                var free = scan.Buffers.FreeSets;
                var initial = full ? retentionLimit : 0;
                free.AddRange(Enumerable.Repeat(new HashSet<int>(), initial));
                var set = Enumerable.Range(0, oversized ? retentionLimit + 1 : 1).ToHashSet();
                scan.Buffers.Missing.Add(0, set);
                using (document)
                {
                    if (!closed)
                    {
                        PdfUaStructureReferences.Finish(scan);
                        if (document.State.StructureReferences != scan.Buffers)
                        {
                            return false;
                        }
                    }
                }

                if (closed)
                {
                    PdfUaStructureReferences.Finish(scan);
                }

                var retained = !full && !oversized;
                return document.State.StructureReferences is null && scan.Buffers.Missing.Count == 0
                    && free.Count == initial + (retained ? 1 : 0) && (!retained || set.Count == 0);
            },
            iter: MaximumRuns * MaximumRuns);

    /// <summary>Builds a paragraph whose kid array names each marked run even when the page no longer draws it.</summary>
    /// <param name="drawn">Whether the run with each marked content ID is drawn.</param>
    /// <param name="indirect">Whether the kid array has its own object number.</param>
    /// <param name="parentTree">Whether the structure tree maps the page back to its paragraph.</param>
    /// <returns>The PDF bytes.</returns>
    private static byte[] Build(bool[] drawn, bool indirect, bool parentTree)
    {
        var pdf = new TaggedPdfBuilder();
        var root = pdf.Reserve();
        var document = pdf.Reserve();
        var paragraph = pdf.Reserve();
        var ids = Enumerable.Range(0, drawn.Length);
        pdf.Content = string.Concat(ids.Where(index => drawn[index]).Select(static index => TaggedPdfBuilder.Text("P", index, 1, 1, "a")));
        var kids = $"[{string.Join(' ', ids.Select(static index => index.ToString(CultureInfo.InvariantCulture)))}]";
        var entry = indirect ? string.Create(CultureInfo.InvariantCulture, $"{pdf.Add(kids)} 0 R") : kids;
        pdf.SetElement(paragraph, "P", document, $"/K {entry}");
        pdf.SetElement(document, "Document", root, string.Create(CultureInfo.InvariantCulture, $"/K {paragraph} 0 R"));
        var parents = string.Join(' ', Enumerable.Repeat(string.Create(CultureInfo.InvariantCulture, $"{paragraph} 0 R"), drawn.Length));
        var tree = parentTree ? $"/ParentTree << /Nums [0 [{parents}]] >>" : string.Empty;
        pdf.Set(root, string.Create(CultureInfo.InvariantCulture, $"<< /Type /StructTreeRoot /K {document} 0 R {tree} >>"));
        pdf.Catalog = string.Create(CultureInfo.InvariantCulture, $"/StructTreeRoot {root} 0 R");
        return pdf.Build();
    }
}
