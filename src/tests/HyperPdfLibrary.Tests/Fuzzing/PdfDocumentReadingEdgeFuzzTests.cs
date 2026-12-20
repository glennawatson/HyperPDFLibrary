// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation classification, prefetch boundaries, kept reads, JSON names and linearization probes.</summary>
public sealed class PdfDocumentReadingEdgeFuzzTests
{
    /// <summary>The page tree of the one page files.</summary>
    private const string Pages = "<< /Type /Pages /Count 1 /Kids [3 0 R] >>";

    /// <summary>The catalog of the files.</summary>
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>The longest random word.</summary>
    private const int LongestWord = 10;

    /// <summary>The most annotations on a page.</summary>
    private const int MostNotes = 4;

    /// <summary>The number of values tried.</summary>
    private const int Samples = 600;

    /// <summary>A random word of letters.</summary>
    private static readonly Gen<string> Words = Gen.Char['A', 'z'].Where(char.IsAsciiLetter).Array[1, LongestWord].Select(static letters => new string(letters));

    /// <summary>A subtype that needs a player, a 3D one, a familiar one or any word.</summary>
    private static readonly Gen<string> Subtypes = Gen.OneOf(
        Gen.OneOf(Gen.Const("Sound"), Gen.Const("Movie"), Gen.Const("Screen"), Gen.Const("RichMedia")),
        Gen.Const("3D"),
        Gen.OneOf(Gen.Const("Link"), Gen.Const("Text"), Gen.Const("Widget"), Gen.Const("FileAttachment")),
        Words);

    /// <summary>The keys that lead outside the content of a page.</summary>
    private static readonly HashSet<string> Outward =
        [with(StringComparer.Ordinal), "Parent", "P", "Prev", "Next", "Dest", "D", "B", "Popup", "IRT", "Metadata", "StructParent", "AF", "Thumb", "PieceInfo"];

    /// <summary>A key that leads out of a page, a familiar one that does not, or any word.</summary>
    private static readonly Gen<string> Keys = Gen.OneOf(
        Gen.OneOf(Gen.Const("Parent"), Gen.Const("P"), Gen.Const("Prev"), Gen.Const("Next"), Gen.Const("Dest"), Gen.Const("D"), Gen.Const("B")),
        Gen.OneOf(Gen.Const("Popup"), Gen.Const("IRT"), Gen.Const("Metadata"), Gen.Const("StructParent"), Gen.Const("AF"), Gen.Const("Thumb"), Gen.Const("PieceInfo")),
        Gen.OneOf(Gen.Const("Resources"), Gen.Const("Contents"), Gen.Const("Kids"), Gen.Const("Annots"), Gen.Const("Length")),
        Words);

    /// <summary>How generated well known text is shaped.</summary>
    private enum TextShape
    {
        /// <summary>A name followed by more.</summary>
        Complete = 0,

        /// <summary>A name at the end of the text.</summary>
        Ending = 1,

        /// <summary>A name with no closing quote.</summary>
        Unclosed = 2,

        /// <summary>A bracket with no quote after it.</summary>
        Unquoted = 3,

        /// <summary>A bracket at the end of the text.</summary>
        Empty = 4,

        /// <summary>No bracket.</summary>
        Unopened = 5,

        /// <summary>No text.</summary>
        Absent = 6,
    }

    /// <summary>What a page's annotations ask for is the sum of what each subtype needs.</summary>
    [Test]
    public void AnnotationsSayWhatTheyNeed() =>
        Subtypes.Array[0, MostNotes].Sample(
            static subtypes =>
            {
                var notes = string.Join(' ', subtypes.Select(static subtype => $"<< /Subtype /{subtype} >>"));
                var expected = PdfAnnotationContent.None;
                foreach (var subtype in subtypes)
                {
                    expected |= subtype switch
                    {
                        "Sound" or "Movie" or "Screen" or "RichMedia" => PdfAnnotationContent.Multimedia,
                        "3D" => PdfAnnotationContent.ThreeD,
                        _ => PdfAnnotationContent.None,
                    };
                }

                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build(Catalog, Pages, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{notes}] >>"),
                    null);
                return PdfDocumentContent.ScanAnnotations(document, 0) == expected;
            },
            iter: Samples);

    /// <summary>A page with no resources, or only forms with none, has no unreadable images.</summary>
    [Test]
    public void PagesWithoutImagesHaveNoneUnreadable() =>
        Gen.Select(Gen.Bool, Gen.Bool, Words).Sample(
            static (resources, forms, name) =>
            {
                var objects = forms ? $" /XObject << /{name} 4 0 R >>" : string.Empty;
                var entry = resources ? $"/Resources <<{objects} >>" : string.Empty;
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build(Catalog, Pages, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] {entry} >>", MiniPdf.Stream("/Subtype /Form /BBox [0 0 1 1]", string.Empty)),
                    null);
                return !PdfDocumentContent.HasUnreadableImages(document, 0);
            },
            iter: Samples);

    /// <summary>Only the keys that lead outside a page's content are left out when loading it ahead.</summary>
    [Test]
    public void PageBoundariesAreNotFollowed() =>
        Keys.Sample(
            static key =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var name = document.Objects.Names.Intern(Encoding.ASCII.GetBytes(key));
                return PdfPrefetcher.Walk.IsPageBoundary(name) == Outward.Contains(key);
            },
            iter: Samples);

    /// <summary>A read is kept, so asking again for the same thing does not read again.</summary>
    [Test]
    public void KeptReadsAreNotRepeated() =>
        Words.Sample(
            value =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var first = PdfReadSnapshots.Read(document, PdfReadKind.Xmp, (_, _) => new string(value), CancellationToken.None);
                var second = PdfReadSnapshots.Read(document, PdfReadKind.Xmp, static (_, _) => string.Empty, CancellationToken.None);
                var owned = PdfReadSnapshots.Read(document, PdfReadKind.PieceInfo, document, (_, _) => new string(value));
                var again = PdfReadSnapshots.Read(document, PdfReadKind.PieceInfo, document, static (_, _) => string.Empty);
                return ReferenceEquals(first, second) && ReferenceEquals(owned, again) && first == value && owned == value
                    && PdfProcessColorants.Cyan.Length != 0 && PdfProcessColorants.Magenta.Length != 0
                    && PdfProcessColorants.Yellow.Length != 0 && PdfProcessColorants.Black.Length != 0;
            },
            iter: Samples);

    /// <summary>A name that is not text is still written, as a value and as a filter.</summary>
    [Test]
    public void NamesThatAreNotTextAreWritten() =>
        Gen.Int[0, byte.MaxValue].Sample(
            static number =>
            {
                var bytes = MiniPdf.Build(Catalog, Pages, $"<< /Type /Page /Parent 2 0 R /Value /#FF{number} /Other 4 0 R >>", "<< /Filter /#FE /Length 0 >>\nstream\n\nendstream");
                using var document = PdfDocumentReader.Open(bytes, null);
                using var output = new MemoryStream();
                PdfObjectTreeJson.Write(document, output, new(), CancellationToken.None);
                var json = Encoding.UTF8.GetString(output.ToArray());
                return json.Contains("\\uFFFD", StringComparison.OrdinalIgnoreCase) || json.Contains('\uFFFD', StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>The main cross-reference offset may point at blank space before the free entry, or at a stream.</summary>
    [Test]
    public void TheMainXrefMayStartWithBlankSpace() =>
        Gen.OneOf(Gen.Const(" "), Gen.Const("\r"), Gen.Const("\n")).Array[0, 3].Sample(
            static blank =>
            {
                const string Marker = "% marker ";
                var space = string.Concat(blank);
                var bytes = MiniPdf.Build(Catalog, Pages, "<< /Type /Page /Parent 2 0 R >>", $"<< /Note ({Marker}{space}0000000000 65535 f) >>", "<< /Type /XRef /Length 0 >>\nstream\n\nendstream");
                using var document = PdfDocumentReader.Open(bytes, null);
                var entry = bytes.AsSpan().IndexOf("% marker "u8) + Marker.Length;
                var page = bytes.AsSpan().IndexOf("3 0 obj"u8);
                var stream = bytes.AsSpan().IndexOf("5 0 obj"u8);
                return PdfLinearizationValidity.HasMainXref(document.Objects, entry)
                    && !PdfLinearizationValidity.HasMainXref(document.Objects, page)
                    && PdfLinearizationValidity.HasMainXref(document.Objects, stream)
                    && !PdfLinearizationValidity.HasMainXref(document.Objects, bytes.Length - 1);
            },
            iter: Samples);

    /// <summary>A file declares linearization only with the key itself, and a key alone gives no parameters.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OnlyTheKeyDeclaresLinearization(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Words, Gen.Int[0, byte.MaxValue]).SampleAsync(
            async (declared, word, version) =>
            {
                var entry = declared
                    ? string.Create(CultureInfo.InvariantCulture, $"/Linearized {version}")
                    : $"/Note /Linearized /{word} 1";
                using var document = PdfDocumentReader.Open(MiniPdf.Build($"<< /Type /Catalog /Pages 2 0 R {entry} >>", "<< /Type /Pages /Count 0 /Kids [] >>"), null);
                return await PdfDocumentLinearization.GetInfoAsync(document, cancellationToken) is null
                    && PdfDocumentLinearization.IsDeclared(document) == (declared || word == "Linearized");
            },
            iter: Samples);

    /// <summary>A name in well known text is the first quoted string after a bracket, with doubled quotes made single.</summary>
    [Test]
    public void WellKnownTextNamesAreReadFromTheFirstString() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<TextShape>())),
            Words,
            Gen.OneOf(Gen.Const('['), Gen.Const('(')),
            Gen.OneOf(Gen.Const("a"), Gen.Const(" "), Gen.Const(","), Gen.Const("]"), Gen.Const("\"")).Array[0, LongestWord],
            Gen.Int[0, LongestWord])).Sample(
            static (shape, keyword, bracket, parts, gap) =>
            {
                var name = string.Concat(parts);
                var quoted = name.Replace("\"", "\"\"", StringComparison.Ordinal);
                var open = $"{keyword}{bracket}{new string(' ', gap)}";
                var text = shape switch
                {
                    TextShape.Complete => $"{open}\"{quoted}\",1]",
                    TextShape.Ending => $"{open}\"{quoted}\"",
                    TextShape.Unclosed => $"{open}\"{quoted}",
                    TextShape.Unquoted => $"{open}{keyword}",
                    TextShape.Empty => open,
                    TextShape.Unopened => keyword,
                    _ => null,
                };
                var expected = shape is TextShape.Complete or TextShape.Ending ? name : null;
                return WellKnownTextNames.Read(text) == expected;
            },
            iter: Samples);
}
