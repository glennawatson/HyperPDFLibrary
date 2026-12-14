// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Portfolio;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks portfolio dictionaries against their attachment, ordering and folder semantics.</summary>
public sealed class PortfolioReaderFuzzTests
{
    /// <summary>The number of generated small portfolios.</summary>
    private const int Samples = 100;

    /// <summary>The reader's maximum number of distinct folders.</summary>
    private const int FolderLimit = 10_000;

    /// <summary>The number of sort keys in the array form of the sample.</summary>
    private const int SortKeyCount = 2;

    /// <summary>Each limit sample allocates one visited set large enough to reach the reader limit.</summary>
    private const int LimitSamples = 8;

    /// <summary>Unresolved, unnamed and valid file specifications retain their attachment positions and folder keys.</summary>
    [Test]
    public void ItemsMatchAttachmentNamesAndIndices() =>
        Gen.Int[0, int.MaxValue].Sample(
            static id =>
            {
                var number = id.ToString(CultureInfo.InvariantCulture);
                using var document = StructureDocuments.Open(
                    $"/Names << /EmbeddedFiles << /Names [(a) 99 0 R (<{number}>b) << /F () >> (c) (named) (d) 4 0 R] >> >> /Collection << >>",
                    "<< /F (plain) /UF (unicode) /CI << /Title (last) >> >>");
                var files = PdfDocumentAttachments.GetAttachments(document);
                var items = PdfDocumentPortfolio.GetPortfolio(document)!.Items;
                return items.Select(static item => item.FileName).SequenceEqual(files.Select(static file => file.Name))
                    && items.Select(static item => item.FileName).SequenceEqual(["Attachment 1", "Attachment 2", "named", "unicode"])
                    && items.Select(static item => item.AttachmentIndex).SequenceEqual(Enumerable.Range(0, files.Count))
                    && items[0].FolderId is null && items[1].FolderId == id && items[^1].Fields["Title"] == "last";
            },
            iter: Samples);

    /// <summary>Valid folder prefixes parse independently of the bytes that follow them.</summary>
    [Test]
    public void FolderIdsIgnoreSuffixBytes() =>
        Gen.Select(Gen.Int[0, int.MaxValue], FuzzInputs.Bytes).Sample(
            static (id, suffix) =>
            {
                var decimalId = id.ToString(CultureInfo.InvariantCulture);
                var prefix = Encoding.ASCII.GetBytes($"<{decimalId}>");
                return PortfolioReader.ReadFolderId([.. prefix, .. suffix]) == id
                    && PortfolioReader.ReadFolderId([]) is null
                    && PortfolioReader.ReadFolderId("abc"u8) is null
                    && PortfolioReader.ReadFolderId("<>x"u8) is null
                    && PortfolioReader.ReadFolderId(Encoding.ASCII.GetBytes($"<-{decimalId}>")) is null;
            },
            iter: Samples);

    /// <summary>Collection items retain folder membership, scalar fields and nested data but not structural keys.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadsFolderAndCollectionItem() =>
        Gen.Int[0, int.MaxValue].SampleAsync(
            static async id =>
            {
                var number = id.ToString(CultureInfo.InvariantCulture);
                using var document = StructureDocuments.Open(
                    $"/Collection << /Folders 4 0 R /Colors << /Background [0 1 0] /CardBorder [1] >> >> /Names << /EmbeddedFiles << /Names [(<{number}>f) 6 0 R] >> >>",
                    $"<< /ID {number} /Name (root) /Desc (folder) /Free [0 {number} 1] /Child 5 0 R >>",
                    "<< /ID 1 /Next 5 0 R >>",
                    $"<< /F (file) /CI << /Type /CollectionItem /Number {number} /Sub << /D (value) >> /Bad [] >> >>");
                var portfolio = PdfDocumentPortfolio.GetPortfolio(document)!;
                var item = portfolio.Items.Single();
                var root = portfolio.RootFolder!;
                var colors = portfolio.Colors!;
                await Assert.That(root.Id).IsEqualTo(id);
                await Assert.That(root.Name).IsEqualTo("root");
                await Assert.That(root.Description).IsEqualTo("folder");
                await Assert.That(root.Created).IsNull();
                await Assert.That(root.Modified).IsNull();
                await Assert.That(root.Children.Single().Id).IsEqualTo(1);
                await Assert.That(root.FreeRanges.Single()).IsEqualTo(new(0, id));
                await Assert.That(item.AttachmentIndex).IsEqualTo(0);
                await Assert.That(item.FolderId).IsEqualTo(id);
                await Assert.That(item.FileName).IsEqualTo("file");
                await Assert.That(item.Fields["Number"]).IsEqualTo(number);
                await Assert.That(item.Fields["Sub"]).IsEqualTo("value");
                await Assert.That(item.Fields.Keys).IsEquivalentTo(["Number", "Sub"]);
                await Assert.That(colors.Background!.SequenceEqual([0D, 1D, 0D])).IsTrue();
                await Assert.That(colors.CardBorder).IsNull();
                await Assert.That(colors.CardBackground).IsNull();
                await Assert.That(colors.PrimaryText).IsNull();
                await Assert.That(colors.SecondaryText).IsNull();
            },
            iter: Samples);

    /// <summary>Sort keys may be single names or arrays, independently of the shape of their directions.</summary>
    [Test]
    public void ReadsSortDirectionsAndOrdersFields() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (keysArray, directionsArray, ascending) =>
            {
                var direction = ascending ? "true" : "false";
                var keys = keysArray ? "[/A /B]" : "/A";
                var directions = directionsArray ? $"[{direction}]" : direction;
                using var document = StructureDocuments.Open(
                    $"/Collection << /Sort << /S {keys} /A {directions} >> /Schema << /A << /O 1 >> /B << /O 0 /Subtype /N /N (count) >> /Skip false >> >>");
                var portfolio = PdfDocumentPortfolio.GetPortfolio(document)!;
                return portfolio.Schema.SequenceEqual([new PdfPortfolioField("B", "N", "count", 0, true, false), new("A", string.Empty, string.Empty, 1, true, false)])
                    && portfolio.Sort[0] == new PdfPortfolioSort("A", ascending)
                    && portfolio.Sort.Count == (keysArray ? SortKeyCount : 1)
                    && (!keysArray || portfolio.Sort[1] == new PdfPortfolioSort("B", directionsArray || ascending));
            },
            iter: Samples);

    /// <summary>A folder at either traversal limit is not visited, even when it is distinct.</summary>
    [Test]
    public void StopsAtFolderCountOrDepth() =>
        Gen.Int[0, PdfLimits.MaxNesting - 1].Sample(
            static depth =>
            {
                var root = new PdfDictionary(null);
                var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
                if (PortfolioReader.ReadFolder(root, PdfLimits.MaxNesting, visited) is not null || visited.Contains(root))
                {
                    return false;
                }

                for (var i = 0; i < FolderLimit; i++)
                {
                    _ = visited.Add(new(null));
                }

                return PortfolioReader.ReadFolder(root, depth, visited) is null && !visited.Contains(root);
            },
            iter: LimitSamples);
}
