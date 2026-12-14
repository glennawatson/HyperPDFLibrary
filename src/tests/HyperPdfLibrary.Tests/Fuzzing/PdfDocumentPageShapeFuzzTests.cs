// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page trees with many inherited attributes, and the order of pages after history steps.</summary>
public sealed class PdfDocumentPageShapeFuzzTests
{
    /// <summary>Enough different media boxes to outgrow the table of inherited attributes.</summary>
    private const int Shapes = 40;

    /// <summary>The first object number of the intermediate nodes.</summary>
    private const int FirstNode = 3;

    /// <summary>More pages than a root node is given room for.</summary>
    private const int FullRoot = 4100;

    /// <summary>A quarter turn in degrees.</summary>
    private const int QuarterTurn = 90;

    /// <summary>The catalog of the files.</summary>
    private const string CatalogBody = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>The widths of the pages moved.</summary>
    private static readonly int[] ThreeWidths = [1, 2, 3];

    /// <summary>Each page keeps the media box of the node above it, however many different ones there are.</summary>
    [Test]
    public void EveryPageInheritsFromItsOwnNode() =>
        Gen.Int[1, Shapes].Array[Shapes, Shapes + Shapes].Sample(
            static widths =>
            {
                using var document = PdfDocumentReader.Open(BuildNodes(widths), null);
                for (var i = 0; i < widths.Length; i++)
                {
                    if (Math.Abs(PdfDocumentPages.GetPage(document, i).MediaBox.Right - widths[i]) > float.Epsilon)
                    {
                        return false;
                    }
                }

                return PdfDocumentCheck.Check(BuildNodes(widths), PdfCheckOptions.Default).IsClean;
            },
            iter: 10);

    /// <summary>A node below one that has the media box needs none of its own.</summary>
    [Test]
    public void AMediaBoxOnTheRootServesTheWholeTree() =>
        Gen.Bool.Sample(static root =>
        {
            const string Box = "/MediaBox [0 0 10 10]";
            var bytes = MiniPdf.Build(
                CatalogBody,
                $"<< /Type /Pages /Count 1 /Kids [3 0 R] {(root ? Box : string.Empty)} >>",
                $"<< /Type /Pages /Parent 2 0 R /Count 1 /Kids [4 0 R] {(root ? string.Empty : Box)} >>",
                "<< /Type /Page /Parent 3 0 R >>");
            return PdfDocumentCheck.Check(bytes, PdfCheckOptions.Default).IsClean;
        });

    /// <summary>Pages moved by a transaction started on the store go back and forward with undo and redo.</summary>
    [Test]
    public void HistoryRestoresThePageOrder() =>
        Gen.Int[0, ThreeWidths.Length - 1].Sample(static start =>
        {
            using var document = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
            MoveLastPageFirst(document, start);

            var moved = Widths(document);
            var undone = PdfDocumentEditing.Undo(document);
            var before = Widths(document);
            var redone = PdfDocumentEditing.Redo(document);
            return undone && redone && moved == "3,1,2" && before == "1,2,3" && Widths(document) == moved;
        });

    /// <summary>Pages written inside the page tree are reordered like any other.</summary>
    [Test]
    public void DirectPagesCanBeReordered() =>
        Gen.Bool.Sample(static direct =>
        {
            using var document = PdfDocumentReader.Open(BuildFlat(ThreeWidths, direct), null);
            PdfDocumentPageOperations.ReorderPages(document, [1, ThreeWidths.Length - 1, 0]);
            return Widths(document) == "2,3,1";
        });

    /// <summary>A page deleted in an open edit is still copied from what was read.</summary>
    [Test]
    public void AClonedPageNeedsNoObject() =>
        Gen.Bool.Sample(static deleted =>
        {
            using var document = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            using var transaction = PdfDocumentEditing.BeginEdit(document, "clone");
            if (deleted)
            {
                transaction.Delete(page.Id);
            }

            return PdfDocumentPageOperations.CloneForEdit(transaction, page).IsName(KnownName.Type, KnownName.Page);
        });

    /// <summary>A root with no room for more pages has its tree written again when pages move or arrive.</summary>
    [Test]
    public void AFullRootIsRewritten() =>
        Gen.Int[1, ThreeWidths.Length].Sample(
            static source =>
            {
                var widths = new int[FullRoot];
                for (var i = 0; i < widths.Length; i++)
                {
                    widths[i] = i + 1;
                }

                using var document = PdfDocumentReader.Open(BuildFlat(widths, false), null);
                PdfDocumentPageOperations.MovePages(document, [FullRoot - 1], 0);
                using var other = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
                PdfDocumentPageOperations.InsertPages(document, 0, other, [source - 1]);
                return document.PageCount == FullRoot + 1 && (int)PdfDocumentPages.GetPage(document, 1).MediaBox.Right == FullRoot
                    && (int)PdfDocumentPages.GetPage(document, 0).MediaBox.Right == source;
            },
            iter: 2);

    /// <summary>A copied page carries its own attributes, so the rotation of the node it joins does not turn it.</summary>
    [Test]
    public void AnInsertedPageKeepsItsOwnRotation() =>
        Gen.Bool.Sample(static rotated =>
        {
            var rotate = rotated ? "/Rotate 90" : string.Empty;
            var bytes = MiniPdf.Build(
                CatalogBody,
                $"<< /Type /Pages /Count 1 /Kids [3 0 R] {rotate} >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 10] >>");
            using var document = PdfDocumentReader.Open(bytes, null);
            using var source = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
            PdfDocumentPageOperations.InsertPages(document, 0, source, [0]);
            return PdfDocumentPages.GetPage(document, 0).Rotation == 0 && PdfDocumentPages.GetPage(document, 1).Rotation == (rotated ? QuarterTurn : 0);
        });

    /// <summary>A copied separation page keeps a list of the copies it was separated with.</summary>
    [Test]
    public void SeparationsAreCarriedWithInsertedPages() =>
        Gen.Bool.Sample(static both =>
        {
            const string Info = "/SeparationInfo << /Pages [3 0 R 4 0 R] /DeviceColorant /Cyan >>";
            var bytes = MiniPdf.Build(
                CatalogBody,
                "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] {Info} >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 2 1] {Info} >>");
            using var source = PdfDocumentReader.Open(bytes, null);
            using var document = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
            PdfDocumentPageOperations.InsertPages(document, 0, source, both ? [0, 1] : [0]);
            return PdfDocumentPages.GetPage(document, 0).Dictionary.ContainsKey(document.Objects.Names.Intern("SeparationInfo"u8));
        });

    /// <summary>Publishing a page set that is already there keeps it, and content beyond a cache is not kept.</summary>
    [Test]
    public void PublishingKeepsWhatIsThere() =>
        Gen.Int[0, ThreeWidths.Length - 1].Sample(static index =>
        {
            using var document = PdfDocumentReader.Open(BuildFlat(ThreeWidths, false), null);
            var page = PdfDocumentTagged.GetMarkedContent(document, index);
            var cache = new PdfMarkedContentPage?[index];
            return ReferenceEquals(PdfDocumentPages.PublishPageSet(document), PdfDocumentPages.GetPageSet(document))
                && ReferenceEquals(PdfDocumentTagged.Keep(document, cache, index, page, 0), page);
        });

    /// <summary>Builds a tree whose pages all hang from the root.</summary>
    /// <param name="widths">The media box widths.</param>
    /// <param name="direct">Whether the pages are written inside the root.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildFlat(int[] widths, bool direct)
    {
        var pages = new string[widths.Length];
        var kids = new string[widths.Length];
        for (var i = 0; i < widths.Length; i++)
        {
            pages[i] = string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {widths[i]} 10] >>");
            kids[i] = direct ? pages[i] : string.Create(CultureInfo.InvariantCulture, $"{FirstNode + i} 0 R");
        }

        var root = string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {widths.Length} /Kids [{string.Join(' ', kids)}] >>");
        return MiniPdf.Build([CatalogBody, root, .. direct ? [] : pages]);
    }

    /// <summary>Moves the last page first, in its own edit, in one the document started or in one the store started.</summary>
    /// <param name="document">The document.</param>
    /// <param name="start">Which way to start the edit.</param>
    private static void MoveLastPageFirst(PdfDocument document, int start)
    {
        if (start == 0)
        {
            PdfDocumentPageOperations.MovePages(document, [ThreeWidths.Length - 1], 0);
            return;
        }

        using var transaction = start == 1
            ? PdfDocumentEditing.BeginEdit(document, "move")
            : StoreTransactions.BeginTransaction(document.Objects, "move");
        PdfDocumentPageOperations.MovePages(document, [ThreeWidths.Length - 1], 0);
        transaction.Commit();
    }

    /// <summary>Lists the page widths in order.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The widths, separated by commas.</returns>
    private static string Widths(PdfDocument document)
    {
        var widths = new int[document.PageCount];
        for (var i = 0; i < widths.Length; i++)
        {
            widths[i] = (int)PdfDocumentPages.GetPage(document, i).MediaBox.Right;
        }

        return string.Join(',', widths);
    }

    /// <summary>Builds a tree of one node for each width, each with one page that inherits it.</summary>
    /// <param name="widths">The media box widths.</param>
    /// <returns>The file.</returns>
    private static byte[] BuildNodes(int[] widths)
    {
        var objects = new List<string>(FirstNode + widths.Length + widths.Length) { CatalogBody };
        var kids = string.Join(' ', Enumerable.Range(0, widths.Length).Select(static i => string.Create(CultureInfo.InvariantCulture, $"{FirstNode + i + i} 0 R")));
        objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {widths.Length} /Kids [{kids}] >>"));
        for (var i = 0; i < widths.Length; i++)
        {
            var node = FirstNode + i + i;
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Parent 2 0 R /Count 1 /Kids [{node + 1} 0 R] /MediaBox [0 0 {widths[i]} 10] >>"));
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent {node} 0 R >>"));
        }

        return MiniPdf.Build([.. objects]);
    }
}
