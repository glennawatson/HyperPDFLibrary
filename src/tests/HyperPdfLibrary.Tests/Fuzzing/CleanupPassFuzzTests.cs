// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the cleanup never removes a resource the page draws, over generated pages.</summary>
public sealed class CleanupPassFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 800;

    /// <summary>The number of the shared resource dictionary.</summary>
    private const int SharedNumber = 6;

    /// <summary>The name of the image the pages draw.</summary>
    private const string Drawn = "Drawn";

    /// <summary>The kinds of resource dictionary.</summary>
    private enum Holder
    {
        /// <summary>Inherited from the page tree.</summary>
        Inherited = 0,

        /// <summary>Written in the page.</summary>
        Inline = 1,

        /// <summary>One indirect dictionary both pages use.</summary>
        Shared = 2,

        /// <summary>Something that is not a dictionary.</summary>
        Broken = 3,
    }

    /// <summary>The kinds of annotation array.</summary>
    private enum Annotations
    {
        /// <summary>No array.</summary>
        None = 0,

        /// <summary>An empty array.</summary>
        Empty = 1,

        /// <summary>An annotation whose appearance borrows the page's resources.</summary>
        Borrowing = 2,
    }

    /// <summary>The cleanup keeps every page drawing what it drew.</summary>
    [Test]
    public void DrawnResourcesSurvive()
    {
        var entries = Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool);
        var extra = Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool);
        Gen.Select(Gen.Enum<Holder>(), Gen.Enum<Annotations>(), entries, Gen.Enum<PdfCleanupItems>(), extra).Sample(
            static (holder, annotations, flags, items, more) =>
                Survives(new(holder, annotations, flags.Item1, flags.Item2, flags.Item3, flags.Item4, flags.Item5, more.Item1, more.Item2, more.Item3), items),
            iter: Samples);
    }

    /// <summary>Runs the cleanup over one document.</summary>
    /// <param name="shape">The document.</param>
    /// <param name="items">The steps to run.</param>
    /// <returns><see langword="true"/> when the drawn image is still listed.</returns>
    private static bool Survives(Shape shape, PdfCleanupItems items)
    {
        using var document = PdfDocumentReader.Open(Build(shape), null);
        if (shape.DirectCatalog)
        {
            document.Objects.Trailer.Set(KnownName.Root, PdfValue.FromDictionary(document.Catalog));
        }

        var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
        scanner.ScanDocument(null, CancellationToken.None);
        CleanupPass.Run(document, scanner, items, new());
        scanner.Return();
        for (var i = 0; i < document.PageCount; i++)
        {
            var resources = PdfDocumentPages.GetPage(document, i).Resources;
            if (!shape.Blank && shape.Holder != Holder.Broken && resources?.GetDictionary(KnownName.XObject)?.GetRaw(document.Objects.Names.Intern(Drawn)).IsReference != true)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds a document with two pages.</summary>
    /// <param name="shape">How it is made.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(in Shape shape)
    {
        var unused = shape.Unused ? " /Spare 5 0 R" : string.Empty;
        var spare = shape.Spare ? " /Extra /DeviceGray" : string.Empty;
        var spaces = shape.Defaults ? $"/DefaultGray /DeviceGray{spare}" : spare;
        var resources = string.Create(CultureInfo.InvariantCulture, $"<< /XObject << /{Drawn} 5 0 R{unused} >> /ColorSpace << {spaces} >> >>");
        var shared = string.Create(CultureInfo.InvariantCulture, $"{SharedNumber} 0 R");
        var own = shape.Holder switch
        {
            Holder.Inherited => string.Empty,
            Holder.Inline => $" /Resources {resources}",
            Holder.Shared => $" /Resources {shared}",
            _ => " /Resources 7",
        };
        var extras = (shape.Thumbnail ? " /Thumb 5 0 R" : string.Empty) + (shape.PieceInfo ? " /PieceInfo << >>" : string.Empty) + Annots(shape.Annotations);
        var page = $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R{own}{extras} >>";
        var kid = shape.DirectPage ? page : "7 0 R";
        var marked = shape.PieceInfo ? " /PieceInfo << >>" : string.Empty;
        var catalog = $"<< /Type /Catalog /Pages 2 0 R{marked} >>";
        return MiniPdf.Build(
            catalog,
            $"<< /Type /Pages /Count 2 /Kids [3 0 R {kid}] /MediaBox [0 0 100 100] /Resources {resources} >>",
            page,
            MiniPdf.Stream(string.Empty, shape.Blank ? "0 g" : $"q 10 0 0 10 0 0 cm /{Drawn} Do Q"),
            MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "g"),
            resources,
            page,
            "<< /Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /AP << /N 9 0 R >> >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "0 g"));
    }

    /// <summary>Writes a page's /Annots entry.</summary>
    /// <param name="annotations">The kind.</param>
    /// <returns>The entry.</returns>
    private static string Annots(Annotations annotations) => annotations switch
    {
        Annotations.None => string.Empty,
        Annotations.Empty => " /Annots []",
        _ => " /Annots [8 0 R]",
    };

    /// <summary>How one generated document is made.</summary>
    /// <param name="Holder">Where the resources are.</param>
    /// <param name="Annotations">The annotations.</param>
    /// <param name="Thumbnail">Whether pages have thumbnails.</param>
    /// <param name="PieceInfo">Whether there is private application data.</param>
    /// <param name="Unused">Whether an image is listed and not drawn.</param>
    /// <param name="Defaults">Whether there is a default colour space.</param>
    /// <param name="DirectPage">Whether the second page is written inside the page tree.</param>
    /// <param name="DirectCatalog">Whether the trailer holds the catalog by value.</param>
    /// <param name="Spare">Whether there is a colour space nothing uses.</param>
    /// <param name="Blank">Whether the pages draw nothing.</param>
    private sealed record Shape(
        Holder Holder,
        Annotations Annotations,
        bool Thumbnail,
        bool PieceInfo,
        bool Unused,
        bool Defaults,
        bool DirectPage,
        bool DirectCatalog,
        bool Spare,
        bool Blank);
}
