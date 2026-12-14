// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks rotated page placement and the resources of printable annotations flattened onto a sheet.</summary>
public sealed class PdfPageImporterFuzzTests
{
    /// <summary>The degrees of a quarter turn.</summary>
    private const int QuarterTurn = 90;

    /// <summary>The number of different upright orientations.</summary>
    private const int Orientations = 4;

    /// <summary>Every corner of the source box lands on a corner of the reported displayed size.</summary>
    [Test]
    public void PageMatrixMatchesDisplayedBounds() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Byte, Gen.Int[0, Orientations - 1]).Sample(static (left, bottom, width, height, turns) =>
        {
            var box = new PdfRectangle(left, bottom, left + width + 1, bottom + height + 1);
            var rotation = turns * QuarterTurn;
            var matrix = PdfPageImporter.GetPageMatrix(box, rotation);
            PdfPageImporter.GetDisplayedSize(box, rotation, out var w, out var h);
            Vector2[] corners = [new(box.Left, box.Bottom), new(box.Right, box.Bottom), new(box.Left, box.Top), new(box.Right, box.Top)];
            var transformed = corners.Select(p => Vector2.Transform(p, matrix)).ToHashSet();
            return transformed.SetEquals([Vector2.Zero, new(w, 0), new(0, h), new(w, h)]);
        });

    /// <summary>An annotation name may already belong to a page XObject. Both operators must still draw their own forms.</summary>
    [Test]
    public void FlatteningNeverOverwritesPageResources() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Bool, Gen.Bool, Gen.Enum<PdfAnnotationFilter>()).Sample(static (mark, collision, rotated, filter) =>
        {
            var existing = collision ? "PdfFlat0" : "Graphic";
            var pdf = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                $"<< /Type /Pages /Kids [3 0 R] /Count 1 /Resources << /XObject << /{existing} 5 0 R >> >> /MediaBox [0 0 8 8] >>",
                $"<< /Type /Page /Parent 2 0 R /CropBox [1 0 8 8] /Rotate {(rotated ? QuarterTurn : 0)} /Contents 4 0 R /Annots [6 0 R] >>",
                MiniPdf.Stream(string.Empty, $"/{existing} Do"),
                MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", $"%page-{mark}\n"),
                "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /F 4 /AP << /N << /Yes 7 0 R >> >> /AS /Yes >>",
                MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", $"%appearance-{mark}\n"));
            using var source = PdfDocumentReader.Open(pdf, null);
            var page = PdfDocumentPages.GetPage(source, 0);
            var target = new PdfDocumentBuilder();
            var importer = new PdfPageImporter(target, source);
            var copy = importer.ImportPage(page, filter);
            var form = importer.ImportForm(page, page.CropBox, filter, rotated);
            _ = target.AddSheet(page.CropBox.Width, page.CropBox.Height, [new(form, Matrix3x2.Identity)]);
            using var output = StoreOpening.Open(target.ToArray(), null);
            var copied = StoreReading.GetObject(output, copy).AsDictionary()!;
            var flattened = StoreReading.GetObject(output, form).AsStream()!;
            var drawn = flattened.Dictionary.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.XObject)!;
            var keep = filter != PdfAnnotationFilter.None;
            var content = Encoding.ASCII.GetString(flattened.DecodeToArray());
            return (copied.GetArray(KnownName.Annots)?.Count ?? 0) == (keep ? 1 : 0) && flattened.Dictionary.ContainsKey(KnownName.Matrix) == rotated
                && HasDrawing(output, drawn, content, existing, $"%page-{mark}\n")
                && (!keep || HasDrawing(output, drawn, content, collision ? "PdfFlat1" : "PdfFlat0", $"%appearance-{mark}\n"));
        });

    /// <summary>Checks that a named drawing operator resolves to its original stream.</summary>
    /// <param name="output">The destination store.</param>
    /// <param name="resources">The XObject dictionary.</param>
    /// <param name="content">The form content.</param>
    /// <param name="name">The resource name.</param>
    /// <param name="expected">The expected source bytes as ASCII.</param>
    /// <returns>Whether the operator names the right form.</returns>
    private static bool HasDrawing(PdfObjectStore output, PdfDictionary resources, string content, string name, string expected) =>
        content.Contains($"/{name} Do", StringComparison.Ordinal) && resources.GetStream(output.Names.Intern(name)) is { } stream && Encoding.ASCII.GetString(stream.DecodeToArray()) == expected;
}
