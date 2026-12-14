// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which annotation appearances are drawn when a page is turned into a form.</summary>
public sealed class PdfFormImporterFuzzTests
{
    /// <summary>The number of generated pages.</summary>
    private const int Samples = 400;

    /// <summary>The most annotations on a page.</summary>
    private const int MaxAnnotations = 4;

    /// <summary>The first annotation's object number.</summary>
    private const int FirstAnnotation = 5;

    /// <summary>The prefix every flattened appearance is named with.</summary>
    private const string Prefix = "/PdfFlat";

    /// <summary>The subtype a widgets only filter keeps.</summary>
    private const string Widget = "Widget";

    /// <summary>The subtype that is never drawn.</summary>
    private const string Popup = "Popup";

    /// <summary>How many of the appearance entries draw their stream.</summary>
    private const int DrawingAppearances = 3;

    /// <summary>How many of the stream entries give it bounds.</summary>
    private const int UsableBounds = 4;

    /// <summary>The content of every appearance.</summary>
    private const string Fill = "0 0 1 1 re f";

    /// <summary>The annotation flags, of which only the first prints.</summary>
    private static readonly string[] Flags = ["/F 4", "/F 6", "/F 2", string.Empty];

    /// <summary>The subtypes, of which a popup is never drawn.</summary>
    private static readonly string[] Subtypes = ["Square", Widget, Popup];

    /// <summary>Appearance entries, with <c>#</c> standing for the appearance stream. The first three draw it.</summary>
    private static readonly string[] Appearances =
    [
        "/AP << /N # >>",
        "/AP << /N << /Yes # >> >> /AS /Yes",
        "/AP << /N << /Yes # >> >>",
        string.Empty,
        "/AP << >>",
        "/AP << /N << >> >>",
        "/AP << /N << /Yes # >> >> /AS /Off",
        "/AP << /N 5 >>",
        "/AP << /N << /Yes 5 >> >>",
    ];

    /// <summary>Appearance stream entries. The first four give it bounds.</summary>
    private static readonly string[] Bounds =
    [
        "/BBox [0 0 1 1]",
        "/Rect [0 0 1 1]",
        "/BBox [0 0 1 1] /Matrix [2 0 0 2 1 1]",
        "/BBox [0 0 1 1] /Matrix [1 0 0]",
        "/BBox [0 0 0 0]",
        "/BBox [0 0 1 1] /Matrix [0 0 0 0 0 0]",
        string.Empty,
    ];

    /// <summary>Annotation rectangles. Only the first has an area.</summary>
    private static readonly string[] Rectangles = ["/Rect [0 0 2 2]", "/Rect [0 0 0 0]", string.Empty];

    /// <summary>Page contents entries.</summary>
    private static readonly string[] Contents = [string.Empty, " /Contents 4 0 R", " /Contents [4 0 R null 4 0 R]"];

    /// <summary>Page resources entries.</summary>
    private static readonly string[] Resources =
    [
        string.Empty,
        " /Resources << /ProcSet [/PDF] >>",
        " /Resources << /XObject << /PdfFlat0 4 0 R /PdfFlat2 4 0 R >> >>",
    ];

    /// <summary>Gets a generator of annotations.</summary>
    private static Gen<Mark> AnyMark =>
        Gen.Select(
            Gen.Int[0, Flags.Length - 1],
            Gen.Int[0, Subtypes.Length - 1],
            Gen.Int[0, Appearances.Length - 1],
            Gen.Int[0, Bounds.Length - 1],
            Gen.Int[0, Rectangles.Length - 1],
            static (flags, subtype, appearance, bounds, rect) => new Mark(flags, subtype, appearance, bounds, rect));

    /// <summary>An appearance is drawn exactly when it is printable, passes the filter and has somewhere to go.</summary>
    [Test]
    public void OnlyUsableAppearancesAreDrawn() =>
        Gen.Select(
            AnyMark.Array[0, MaxAnnotations],
            Gen.Int[0, Contents.Length - 1],
            Gen.Int[0, Resources.Length - 1],
            Gen.Enum<PdfAnnotationFilter>(),
            Gen.Bool).Sample(
            static (marks, contents, resources, filter, rotated) =>
            {
                using var source = PdfDocumentReader.Open(Build(marks, contents, resources), null);
                var page = PdfDocumentPages.GetPage(source, 0);
                var target = new PdfDocumentBuilder();
                var form = new PdfPageImporter(target, source).ImportForm(page, page.CropBox, filter, rotated);
                _ = target.AddSheet(page.CropBox.Width, page.CropBox.Height, [new(form, Matrix3x2.Identity)]);
                using var output = StoreOpening.Open(target.ToArray(), null);
                var written = StoreReading.GetObject(output, form).AsStream()!;
                var content = Encoding.ASCII.GetString(written.DecodeToArray());
                var expected = marks.Count(mark => IsDrawn(mark, filter));
                return Occurrences(content, Prefix) == expected && ResolvesAll(output, written, content);
            },
            iter: Samples);

    /// <summary>Every kind of appearance entry on a printable annotation is drawn or left out as the model says.</summary>
    [Test]
    public void EveryAppearanceEntryIsDrawnOrLeftOut() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Range(0, Appearances.Length - 1)))
            .Sample(static appearance =>
            {
                using var source = PdfDocumentReader.Open(Build([new(0, 0, appearance, 0, 0)], 1, 0), null);
                var page = PdfDocumentPages.GetPage(source, 0);
                var target = new PdfDocumentBuilder();
                var form = new PdfPageImporter(target, source).ImportForm(page, page.CropBox, PdfAnnotationFilter.All, false);
                _ = target.AddSheet(page.CropBox.Width, page.CropBox.Height, [new(form, Matrix3x2.Identity)]);
                using var output = StoreOpening.Open(target.ToArray(), null);
                var content = Encoding.ASCII.GetString(StoreReading.GetObject(output, form).AsStream()!.DecodeToArray());
                return Occurrences(content, Prefix) == (appearance < DrawingAppearances ? 1 : 0);
            });

    /// <summary>A drawn appearance joins the page's resources, keeping the entries already there.</summary>
    [Test]
    public void DrawnAppearancesKeepTheOtherResources() =>
        Gen.Int[0, Resources.Length - 1].Sample(static resources =>
        {
            using var source = PdfDocumentReader.Open(Build([new(0, 0, 0, 0, 0)], 1, resources), null);
            var page = PdfDocumentPages.GetPage(source, 0);
            var target = new PdfDocumentBuilder();
            var form = new PdfPageImporter(target, source).ImportForm(page, page.CropBox, PdfAnnotationFilter.All, false);
            _ = target.AddSheet(page.CropBox.Width, page.CropBox.Height, [new(form, Matrix3x2.Identity)]);
            using var output = StoreOpening.Open(target.ToArray(), null);
            var written = StoreReading.GetObject(output, form).AsStream()!;
            var kept = written.Dictionary.GetDictionary(KnownName.Resources)!;
            var content = Encoding.ASCII.GetString(written.DecodeToArray());
            var before = page.Resources?.ContainsKey(source.Objects.Names.Intern("ProcSet"u8)) == true;
            return Occurrences(content, Prefix) == 1 && kept.ContainsKey(output.Names.Intern("ProcSet"u8)) == before;
        });

    /// <summary>An appearance stored in place rather than as an object is not drawn.</summary>
    [Test]
    public void DirectAppearanceStreamsAreNotDrawn() =>
        Gen.Bool.Sample(static states =>
        {
            using var source = PdfDocumentReader.Open(Build([new(0, 0, 0, 0, 0)], 1, 0), null);
            var store = source.Objects;
            var bounds = new PdfDictionary(store, 1);
            bounds.Set(KnownName.BBox, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 0, 1, 1])));
            var stream = PdfValue.FromStream(new(bounds, "q Q"u8.ToArray()));
            var normal = stream;
            if (states)
            {
                var choices = new PdfDictionary(store, 1);
                choices.Set(store.Names.Intern("Yes"u8), stream);
                normal = PdfValue.FromDictionary(choices);
            }

            var appearance = new PdfDictionary(store, 1);
            appearance.Set(KnownName.N, normal);
            var annotation = StoreReading.GetObject(store, new(FirstAnnotation, 0)).AsDictionary()!.Clone();
            annotation.Set(KnownName.AP, PdfValue.FromDictionary(appearance));
            StoreEditing.Replace(store, new(FirstAnnotation, 0), PdfValue.FromDictionary(annotation));
            var page = PdfDocumentPages.GetPage(source, 0);
            var target = new PdfDocumentBuilder();
            var form = new PdfPageImporter(target, source).ImportForm(page, page.CropBox, PdfAnnotationFilter.All, false);
            _ = target.AddSheet(1, 1, [new(form, Matrix3x2.Identity)]);
            using var output = StoreOpening.Open(target.ToArray(), null);
            return Occurrences(Encoding.ASCII.GetString(StoreReading.GetObject(output, form).AsStream()!.DecodeToArray()), Prefix) == 0;
        });

    /// <summary>Gets whether the model expects an annotation to be drawn.</summary>
    /// <param name="mark">The annotation.</param>
    /// <param name="filter">Which annotations are kept.</param>
    /// <returns>Whether it is drawn.</returns>
    private static bool IsDrawn(Mark mark, PdfAnnotationFilter filter)
    {
        var kept = filter == PdfAnnotationFilter.All || (filter == PdfAnnotationFilter.WidgetsOnly && Subtypes[mark.Subtype] == Widget);
        var printable = mark.Flags == 0 && Subtypes[mark.Subtype] != Popup;
        return kept && printable && mark.Appearance < DrawingAppearances && mark.Bounds < UsableBounds && mark.Rect == 0;
    }

    /// <summary>Counts how often some text occurs.</summary>
    /// <param name="content">The content.</param>
    /// <param name="value">The text.</param>
    /// <returns>The count.</returns>
    private static int Occurrences(string content, string value) => content.Split(value).Length - 1;

    /// <summary>Checks that every drawing operator names a form in the resources.</summary>
    /// <param name="output">The written file.</param>
    /// <param name="form">The page's form.</param>
    /// <param name="content">Its content.</param>
    /// <returns>Whether every name resolves to a stream.</returns>
    private static bool ResolvesAll(PdfObjectStore output, PdfStream form, string content)
    {
        var words = content.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var drawn = form.Dictionary.GetDictionary(KnownName.Resources)?.GetDictionary(KnownName.XObject);
        return words.Where(static word => word.StartsWith(Prefix, StringComparison.Ordinal))
            .All(word => drawn?.GetStream(output.Names.Intern(word[1..])) is not null);
    }

    /// <summary>Builds a page with the annotations.</summary>
    /// <param name="marks">The annotations.</param>
    /// <param name="contents">Which contents entry.</param>
    /// <param name="resources">Which resources entry.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Mark[] marks, int contents, int resources)
    {
        var references = new StringBuilder("7 ");
        for (var i = 0; i < marks.Length; i++)
        {
            _ = references.Append(CultureInfo.InvariantCulture, $"{FirstAnnotation + i} 0 R ");
        }

        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 8 8]{Contents[contents]}{Resources[resources]} /Annots [{references}] >>",
            MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", Fill),
        ];
        var stream = FirstAnnotation + marks.Length;
        for (var i = 0; i < marks.Length; i++)
        {
            var mark = marks[i];
            var appearance = Appearances[mark.Appearance].Replace("#", string.Create(CultureInfo.InvariantCulture, $"{stream + i} 0 R"), StringComparison.Ordinal);
            objects.Add($"<< /Type /Annot /Subtype /{Subtypes[mark.Subtype]} {Flags[mark.Flags]} {Rectangles[mark.Rect]} {appearance} >>");
        }

        foreach (var mark in marks)
        {
            objects.Add(MiniPdf.Stream($"/Type /XObject /Subtype /Form {Bounds[mark.Bounds]}", Fill));
        }

        return MiniPdf.Build([.. objects]);
    }

    /// <summary>One generated annotation, as indexes into the choices.</summary>
    /// <param name="Flags">The flags.</param>
    /// <param name="Subtype">The subtype.</param>
    /// <param name="Appearance">The appearance entry.</param>
    /// <param name="Bounds">The appearance stream's bounds.</param>
    /// <param name="Rect">The annotation's rectangle.</param>
    private sealed record Mark(int Flags, int Subtype, int Appearance, int Bounds, int Rect);
}
