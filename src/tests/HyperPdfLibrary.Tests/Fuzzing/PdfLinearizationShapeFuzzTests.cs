// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Linearizes files with every kind of object grouping and every kind of page the writer refuses.</summary>
public sealed class PdfLinearizationShapeFuzzTests
{
    /// <summary>The largest generated page count.</summary>
    private const int MaxPages = 4;

    /// <summary>The generated document variants.</summary>
    private const int Samples = 64;

    /// <summary>The object number of the first page.</summary>
    private const int FirstPage = 3;

    /// <summary>A resources entry with nothing in it.</summary>
    private const string EmptyResources = " /Resources << >>";

    /// <summary>A catalog over the page tree in object 2.</summary>
    private const string RootCatalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>Where the pages' resources come from.</summary>
    private enum ResourceSource
    {
        /// <summary>No resources anywhere.</summary>
        None = 0,

        /// <summary>Inherited from the page tree.</summary>
        Inherited = 1,

        /// <summary>Each page's own.</summary>
        Own = 2,

        /// <summary>Inherited through a parent chain that loops.</summary>
        Looping = 3,
    }

    /// <summary>A file of any shape linearizes, and its hints name the reopened pages.</summary>
    /// <param name="cancellationToken">Cancels writing and reading.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task EveryGroupingKeepsThePages(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxPages], Gen.Enum<ResourceSource>(), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            async (pages, resources, shared, outline, openAction, stray) =>
            {
                var file = Build(pages, resources, shared, outline, openAction, stray);
                using var document = PdfDocumentReader.Open(file, null);
                var linearized = PdfLinearizedWriter.Save(document);
                using var reopened = PdfDocumentReader.Open(linearized, null);
                var ranges = await PdfLinearizationHints.GetPageRangesAsync(reopened, cancellationToken);
                await Assert.That(reopened.PageCount).IsEqualTo(pages);
                await Assert.That(ranges!.Length).IsEqualTo(pages);
                for (var i = 0; i < pages; i++)
                {
                    await Assert.That(ranges[i].FirstObjectNumber).IsEqualTo(PdfDocumentPages.GetPage(reopened, i).Id.Number);
                }
            },
            iter: Samples);

    /// <summary>A file with no pages, a page written in place or a page listed twice cannot be linearized.</summary>
    [Test]
    public void PagesWithoutTheirOwnObjectAreRefused() =>
        Gen.OneOf(
            Gen.Const<string[]>([RootCatalog, "<< /Type /Pages /Count 0 /Kids [] >>"]),
            Gen.Const<string[]>([RootCatalog, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /MediaBox [0 0 1 1] >>] >>"]),
            Gen.Const<string[]>([RootCatalog, "<< /Type /Pages /Count 2 /Kids [3 0 R 3 0 R] >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>"])).Sample(static objects =>
        {
            using var document = PdfDocumentReader.Open(MiniPdf.Build(objects), null);
            try
            {
                _ = PdfLinearizedWriter.Save(document);
                return false;
            }
            catch (PdfException exception)
            {
                return exception.Error == PdfError.Format;
            }
        });

    /// <summary>A file whose header and catalog name no version is written as PDF 1.4.</summary>
    [Test]
    public void UnnamedVersionsAreWrittenAsOneFour() =>
        Gen.Bool.Sample(static linearized =>
        {
            var file = TestPdf.Create(1);
            "x.y"u8.CopyTo(file.AsSpan("%PDF-".Length));
            using var document = PdfDocumentReader.Open(file, null);
            var saved = linearized ? PdfLinearizedWriter.Save(document) : PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Classic);
            return saved.AsSpan().StartsWith("%PDF-1.4"u8);
        });

    /// <summary>Builds a file of one shape.</summary>
    /// <param name="pages">The page count.</param>
    /// <param name="resources">Where the resources are.</param>
    /// <param name="shared">Whether the later pages use one object the first does not.</param>
    /// <param name="outline">Whether the document has outlines that open with it.</param>
    /// <param name="openAction">Whether the catalog has an open action.</param>
    /// <param name="stray">Whether a page refers to objects that do not exist.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int pages, ResourceSource resources, bool shared, bool outline, bool openAction, bool stray)
    {
        var sharedNumber = FirstPage + pages;
        var outlines = outline ? string.Create(CultureInfo.InvariantCulture, $" /Outlines {sharedNumber + 1} 0 R /PageMode /UseOutlines") : string.Empty;
        var open = openAction ? " /OpenAction << /S /GoTo /D [3 0 R /Fit] >>" : string.Empty;
        List<string> objects = [$"<< /Type /Catalog /Pages 2 0 R{outlines}{open} >>", PageTree(pages, resources)];
        var own = resources == ResourceSource.Own ? EmptyResources : string.Empty;
        var missing = stray ? " /Missing [999 0 R 0 0 R]" : string.Empty;
        for (var i = 0; i < pages; i++)
        {
            var use = shared && i > 0 ? string.Create(CultureInfo.InvariantCulture, $" /Shared {sharedNumber} 0 R") : string.Empty;
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10]{own}{use}{missing} >>");
        }

        objects.Add("42");
        objects.Add("<< /Type /Outlines /Count 0 >>");
        return MiniPdf.Build([.. objects]);
    }

    /// <summary>Writes the page tree root over the pages.</summary>
    /// <param name="pages">The page count.</param>
    /// <param name="resources">Where the resources are.</param>
    /// <returns>The object body.</returns>
    private static string PageTree(int pages, ResourceSource resources)
    {
        var kids = new StringBuilder();
        for (var i = 0; i < pages; i++)
        {
            _ = kids.Append(CultureInfo.InvariantCulture, $"{FirstPage + i} 0 R ");
        }

        var inherited = resources == ResourceSource.Inherited ? EmptyResources : string.Empty;
        var parent = resources == ResourceSource.Looping ? " /Parent 2 0 R" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {pages} /Kids [{kids}]{inherited}{parent} >>");
    }
}
