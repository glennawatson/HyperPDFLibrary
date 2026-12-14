// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Flattens pages whose annotation lists hold every kind of entry.</summary>
public sealed class PdfFlattenPagesFuzzTests
{
    /// <summary>The number of generated pages.</summary>
    private const int Samples = 20_000;

    /// <summary>The most annotations on a page.</summary>
    private const int Annotations = 4;

    /// <summary>The annotations a list may hold.</summary>
    private static readonly string[] Pieces =
    [
        "null",
        "7",
        "6 0 R",
        "7 0 R",
        "8 0 R",
        "9 0 R",
        "<< /Subtype /Square /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
        "<< /Subtype /Square /Rect [1 1 9 9] /F 16 /AP << /N 5 0 R /D << /On 5 0 R /Off << >> >> >> >>",
        "<< /Subtype /Square /F 16 /AP << /N 5 0 R >> >>",
        "<< /Subtype /Square /F 2 /AP << /N 5 0 R >> >>",
        "<< /Subtype /Popup /Parent 6 0 R /Rect [1 1 9 9] >>",
        "<< /Subtype /Text /IRT 6 0 R /RT /R /Rect [1 1 9 9] >>",
        "<< /Subtype /Widget /Rect [1 1 9 9] >>",
        "<< /Subtype /Link /Rect [1 1 9 9] >>",
        "<< /Subtype /Link /IRT 6 0 R /Rect [1 1 9 9] >>",
        "<< /Subtype /Square /OC 10 0 R /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
        "<< /Subtype /Square /BM /Multiply /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
        "<< /Subtype /Square /BM /Normal /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
        "<< /Subtype /Square /BM /Compatible /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
        "<< /Subtype /FreeText /F 16 /Contents (text) /DA (0 g /Helv 12 Tf) /Rect [1 1 90 90] >>",
        "12 0 R",
        "13 0 R",
        "14 0 R",
    ];

    /// <summary>Every flattened file still has its page.</summary>
    [Test]
    public void FlattenedPagesStayReadable() =>
        Gen.Select(Gen.Int[0, Pieces.Length - 1].Array[0, Annotations], Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool), Gen.Bool).Sample(
            static (entries, shape, bake) =>
            {
                using var document = PdfDocumentReader.Open(Build(entries, new(shape.Item1, shape.Item2, shape.Item3, shape.Item4)), null);
                var options = PdfFlattenOptions.Default with { BakeRotation = bake, RedrawFields = !bake };
                _ = PdfDocumentFlattening.FlattenAll(document, options, CancellationToken.None);
                return document.PageCount == 1;
            },
            iter: Samples);

    /// <summary>A reply to a flattened annotation is unlinked, whether it is written in the list or on its own.</summary>
    [Test]
    public void RepliesToAFlattenedAnnotationAreUnlinked() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("<< /Subtype /Link /IRT 6 0 R /Rect [1 1 9 9] >>", "8 0 R")),
            Gen.Int[0, Pieces.Length - 1].Array[0, Annotations],
            Gen.Const(shape.Flag()))).Sample(
            static (reply, others, indirect) =>
            {
                int[] entries = [Array.IndexOf(Pieces, "6 0 R"), Array.IndexOf(Pieces, reply), .. others];
                using var document = PdfDocumentReader.Open(Build(entries, new(false, indirect, false, false)), null);
                _ = PdfDocumentFlattening.FlattenAll(document, PdfFlattenOptions.Default, CancellationToken.None);
                return document.PageCount == 1;
            });

    /// <summary>A fixed size annotation on a turned page is flattened upright, with or without a second appearance.</summary>
    [Test]
    public void FixedSizeAnnotationsOnATurnedPageFlatten() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                "<< /Subtype /FreeText /F 16 /Contents (text) /DA (0 g /Helv 12 Tf) /Rect [1 1 90 90] >>",
                "<< /Subtype /Square /Rect [1 1 9 9] /F 16 /AP << /N 5 0 R /D << /On 5 0 R /Off << >> >> >> >>")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Int[0, Pieces.Length - 1].Array[0, Annotations - 1])).Sample(static (piece, rotated, bake, others) =>
        {
            int[] entries = [Array.IndexOf(Pieces, piece), .. others];
            using var document = PdfDocumentReader.Open(Build(entries, new(rotated, false, false, false)), null);
            _ = PdfDocumentFlattening.FlattenAll(document, PdfFlattenOptions.Default with { BakeRotation = bake }, CancellationToken.None);
            return document.PageCount == 1;
        });

    /// <summary>Writes a one page file whose annotations are the chosen pieces.</summary>
    /// <param name="entries">The pieces.</param>
    /// <param name="shape">How the file is written.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int[] entries, Shape shape)
    {
        var list = $"[{string.Join(' ', Array.ConvertAll(entries, static at => Pieces[at]))}]";
        var turn = shape.Rotated ? "/Rotate 90" : string.Empty;
        var annotations = entries.Length == 0 && !shape.Indirect ? string.Empty : $"/Annots {(shape.Indirect ? "4 0 R" : list)}";
        var metadata = shape.Claimed ? "/Metadata 11 0 R" : string.Empty;
        var redraw = shape.Indirect ? "/NeedAppearances true" : string.Empty;
        var form = shape.Form ? $"/AcroForm << /Fields [9 0 R 12 0 R 13 0 R 14 0 R] {redraw} >>" : string.Empty;
        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {form} {metadata} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] {turn} {annotations} >>",
            list,
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 8 8]", "0 0 8 8 re f"),
            "<< /Subtype /Square /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
            "<< /Subtype /Popup /Parent 6 0 R /Rect [1 1 9 9] >>",
            "<< /Subtype /Text /IRT 6 0 R /RT /R /Rect [1 1 9 9] >>",
            "<< /Subtype /Widget /FT /Tx /T (drawn) /F 16 /Rect [1 1 9 9] /AP << /N 5 0 R >> >>",
            "<< /Type /OCG /Name (Layer) >>",
            MiniPdf.Stream(
                "/Type /Metadata /Subtype /XML",
                "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
                + "<rdf:Description xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='1' pdfaid:conformance='B'/></rdf:RDF></x:xmpmeta>"),
            "<< /Subtype /Widget /FT /Tx /T (text) /V (value) /DA (0 g /Helv 12 Tf) /Rect [1 1 90 20] >>",
            "<< /Subtype /Widget /FT /Btn /T (check) /V /Yes /Rect [1 1 20 20] >>",
            "<< /Subtype /Widget /FT /Sig /T (signature) /Rect [1 1 90 20] >>");
    }

    /// <summary>How a file is written.</summary>
    /// <param name="Rotated">Whether the page is turned.</param>
    /// <param name="Indirect">Whether /Annots is its own object.</param>
    /// <param name="Claimed">Whether the file claims PDF/A-1.</param>
    /// <param name="Form">Whether the catalog lists the form fields.</param>
    private sealed record Shape(bool Rotated, bool Indirect, bool Claimed, bool Form);
}
