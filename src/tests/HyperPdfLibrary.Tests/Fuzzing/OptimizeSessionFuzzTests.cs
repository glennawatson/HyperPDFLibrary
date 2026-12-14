// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that optimisation runs finish, or stop when asked, over generated documents and options.</summary>
public sealed class OptimizeSessionFuzzTests
{
    /// <summary>The number of generated runs.</summary>
    private const int Samples = 1500;

    /// <summary>The number of on and off options.</summary>
    private const int Switches = 8;

    /// <summary>The side of a generated image, in pixels.</summary>
    private const int ImageSide = 64;

    /// <summary>The phase value that runs with no progress sink.</summary>
    private const int Unwatched = -2;

    /// <summary>The bytes between the two shades of an image.</summary>
    private const int Stripe = 3;

    /// <summary>The confidence of a recognised word.</summary>
    private const float Confidence = 90;

    /// <summary>The right edge of a recognised word.</summary>
    private const float WordRight = 9;

    /// <summary>The bottom edge of a recognised word.</summary>
    private const float WordBottom = 4;

    /// <summary>The pages of the plain document.</summary>
    private const int PlainPages = 2;

    /// <summary>The page tree of the one-page documents.</summary>
    private const string PageTree = "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >>";

    /// <summary>The descriptor of the first copy of the font.</summary>
    private const string Descriptor =
        "<< /Type /FontDescriptor /FontName /PVLTestSans /Flags 32 /FontBBox [0 -200 1000 800] /Ascent 800 /Descent -200 /FontFile2 8 0 R >>";

    /// <summary>The first copy of the font.</summary>
    private const string Font = "<< /Type /Font /Subtype /TrueType /BaseFont /PVLTestSans /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>";

    /// <summary>The kinds of document.</summary>
    private enum Kind
    {
        /// <summary>Two plain pages.</summary>
        Plain = 0,

        /// <summary>Fonts and images that repeat, with every font shown.</summary>
        Twins = 1,

        /// <summary>Repeated fonts where only the first is shown.</summary>
        FirstFontOnly = 2,

        /// <summary>Repeated fonts where only the second is shown.</summary>
        SecondFontOnly = 3,

        /// <summary>A signed document.</summary>
        Signed = 4,

        /// <summary>A header whose version is not a number.</summary>
        OddVersion = 5,

        /// <summary>A header with no version.</summary>
        NoVersion = 6,

        /// <summary>An encrypted document that opens with no password.</summary>
        Encrypted = 7,

        /// <summary>An encrypted document with no file identifier.</summary>
        Unnamed = 8,

        /// <summary>A document claiming PDF/A-1.</summary>
        Archive = 9,

        /// <summary>A document with object streams and a cross-reference stream.</summary>
        Compressed = 10,

        /// <summary>A signed document with a page that is only an image.</summary>
        SignedScan = 11,

        /// <summary>A page written inside the page tree instead of as an object.</summary>
        DirectPage = 12,
    }

    /// <summary>A run writes a file, or stops with the cancellation that was asked for.</summary>
    [Test]
    public void RunsFinishOrStop()
    {
        var options = Gen.Select(
            Gen.Bool.Array[Switches],
            Gen.Enum<PdfOptimizeImageCodec>(),
            Gen.Enum<PdfJbig2Mode>(),
            Gen.Enum<PdfCleanupItems>(),
            static (switches, codec, jbig2, cleanup) => PdfOptimizeOptions.Smaller with
            {
                OptimizeImages = switches[0],
                RemoveDuplicates = switches[1],
                SubsetFonts = switches[2],
                UseObjectStreams = switches[3],
                RemoveEncryption = switches[4],
                AllowIncrementalWhenSigned = switches[5],
                AddInferredTags = switches[6],
                OcrWords = switches[Switches - 1] ? static _ => [new("word", new(1, 1, WordRight, WordBottom), Confidence)] : null,
                ImageCodec = codec,
                Jbig2 = jbig2,
                Cleanup = cleanup,
            });
        var stop = Gen.OneOf(Gen.Int[Unwatched, -1], Gen.Int[0, (int)PdfOptimizePhase.Done]);
        Gen.Select(Gen.Enum<Kind>(), options, stop, Gen.Bool).Sample(Completes, iter: Samples);
    }

    /// <summary>A session given back before it prepared anything has no working copy to dispose.</summary>
    [Test]
    public void UnusedSessionsAreGivenBack() =>
        Gen.Select(Gen.Int[1, Switches], Gen.Bool, Gen.Bool).Sample(
            static (pages, subset, streams) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(pages), null);
                var options = PdfOptimizeOptions.Smaller with { SubsetFonts = subset, UseObjectStreams = streams };

                var session = OptimizeSession.Rent(document, options, null, CancellationToken.None);
                session.Return();

                return document.PageCount == pages;
            },
            iter: Switches * Switches);

    /// <summary>Runs one optimisation.</summary>
    /// <param name="kind">The document.</param>
    /// <param name="options">The options.</param>
    /// <param name="stop">The phase to cancel at, or a negative number to let it run.</param>
    /// <param name="owned">Whether the session may change the document rather than a copy of it.</param>
    /// <returns><see langword="true"/> when a file was written or the run was cancelled.</returns>
    private static bool Completes(Kind kind, PdfOptimizeOptions options, int stop, bool owned)
    {
        using var document = PdfDocumentReader.Open(Build(kind), null);
        if (kind == Kind.Unnamed)
        {
            _ = document.Objects.Trailer.Remove(KnownName.ID);
        }

        using var cancellation = new CancellationTokenSource();
        var progress = stop == Unwatched ? null : new StopAt(stop, cancellation);
        var session = OptimizeSession.Rent(document, options, progress, owned, cancellation.Token);
        try
        {
            using var output = new MemoryStream();
            var plan = session.Prepare();
            var report = session.Finish(plan.WriteTo(output, cancellation.Token), plan);
            return report.BytesAfter == output.Length;
        }
        catch (OperationCanceledException)
        {
            return stop >= 0;
        }
        finally
        {
            session.Return();
            session.Return();
        }
    }

    /// <summary>Builds a document.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Kind kind) => kind switch
    {
        Kind.Plain => TestPdf.Create(PlainPages),
        Kind.Twins => Twins("BT /F1 12 Tf 10 50 Td (Hi) Tj /F2 12 Tf (Yo) Tj ET"),
        Kind.FirstFontOnly => Twins("BT /F1 12 Tf 10 50 Td (Hi) Tj ET"),
        Kind.SecondFontOnly => Twins("BT /F2 12 Tf 10 50 Td (Hi) Tj ET"),
        Kind.Signed => Signed(),
        Kind.OddVersion => Versioned("1.."),
        Kind.NoVersion => Versioned("x.y"),
        Kind.Archive => Archive(),
        Kind.Compressed => TestPdf.CreateCompressed(),
        Kind.SignedScan => SignedScan(),
        Kind.DirectPage => MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /Contents 3 0 R /MediaBox [0 0 100 100] >>] >>",
            MiniPdf.Stream(string.Empty, "0 0 m 10 10 l S")),
        _ => EncryptionTestFiles.Encrypt(
            TestPdf.Create(1),
            new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = string.Empty, OwnerPassword = TestPasswords.Create() },
            false),
    };

    /// <summary>Builds a signed document: a signature field with a value.</summary>
    /// <returns>The file.</returns>
    private static byte[] Signed() => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
        PageTree,
        "<< /Type /Page /Parent 2 0 R >>",
        "<< /FT /Sig /T (Signature) /V 5 0 R >>",
        "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached >>");

    /// <summary>Builds a signed document whose page draws only an image.</summary>
    /// <returns>The file.</returns>
    private static byte[] SignedScan() => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
        PageTree,
        "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /A 7 0 R >> >> /Contents 6 0 R >>",
        "<< /FT /Sig /T (Signature) /V 5 0 R >>",
        "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached >>",
        MiniPdf.Stream(string.Empty, "q 100 0 0 100 0 0 cm /A Do Q"),
        Image(string.Empty, 'a'));

    /// <summary>Builds a plain document with a header version the reader cannot use.</summary>
    /// <param name="version">Three bytes to put in place of the version.</param>
    /// <returns>The file.</returns>
    private static byte[] Versioned(string version)
    {
        var file = TestPdf.Create(1);
        _ = Encoding.ASCII.GetBytes(version, file.AsSpan("%PDF-".Length));
        return file;
    }

    /// <summary>Builds a document whose metadata claims PDF/A-1.</summary>
    /// <returns>The file.</returns>
    private static byte[] Archive()
    {
        const string Packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>1</pdfaid:part>"
            + "<pdfaid:conformance>B</pdfaid:conformance></rdf:Description></rdf:RDF></x:xmpmeta>";
        return MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
            PageTree,
            "<< /Type /Page /Parent 2 0 R >>",
            MiniPdf.Stream("/Type /Metadata /Subtype /XML", Packet));
    }

    /// <summary>Builds a document with two copies of one font, and images whose masks are copies of each other.</summary>
    /// <param name="content">The page content.</param>
    /// <returns>The file.</returns>
    private static byte[] Twins(string content)
    {
        var program = Encoding.Latin1.GetString(TestFont.Create());
        var file = MiniPdf.Stream(string.Create(CultureInfo.InvariantCulture, $"/Length1 {program.Length}"), program);
        var mask = Image(string.Empty, 'm');
        var masked = Image(" /SMask 12 0 R", 'a');

        // A and C are copies, both drawn; D is another copy drawn only inside a pattern, where its size is unknown.
        // E claims a coding its data is not in.
        const string Draw = " q 10 0 0 10 0 0 cm /A Do Q q 10 0 0 10 20 0 cm /B Do Q q 10 0 0 10 40 0 cm /C Do Q"
            + " q 10 0 0 10 60 0 cm /E Do Q /Pattern cs /P scn 0 0 5 5 re f";
        return MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            PageTree,
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R /F2 7 0 R >> /XObject << /A 10 0 R /B 11 0 R /C 14 0 R /E 18 0 R >>"
                + " /Pattern << /P 17 0 R >> >> /Contents 4 0 R >>",
            MiniPdf.Stream(string.Empty, content + Draw),
            Font,
            Descriptor,
            Font.Replace("6 0 R", "9 0 R", StringComparison.Ordinal),
            file,
            Descriptor.Replace("8 0 R", "15 0 R", StringComparison.Ordinal),
            masked,
            Image(" /SMask 13 0 R", 'b'),
            mask,
            mask,
            masked,
            file,
            masked,
            MiniPdf.Stream(
                "/Type /Pattern /PatternType 1 /PaintType 1 /BBox [0 0 5 5] /XStep 5 /YStep 5 /Resources << /XObject << /D 16 0 R >> >>",
                "/D Do"),
            MiniPdf.Stream(
                string.Create(CultureInfo.InvariantCulture, $"/Type /XObject /Subtype /Image /Width {ImageSide} /Height {ImageSide} /Filter /JPXDecode"),
                content));
    }

    /// <summary>Writes a small striped grey image.</summary>
    /// <param name="entries">Extra dictionary entries.</param>
    /// <param name="sample">The darker of the two shades.</param>
    /// <returns>The stream object.</returns>
    private static string Image(string entries, char sample) => MiniPdf.Stream(
        string.Create(CultureInfo.InvariantCulture, $"/Type /XObject /Subtype /Image /Width {ImageSide} /Height {ImageSide} /ColorSpace /DeviceGray /BitsPerComponent 8{entries}"),
        string.Create(ImageSide * ImageSide, sample, static (pixels, shade) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i % Stripe == 0 ? (char)(shade + 1) : shade;
            }
        }));

    /// <summary>Cancels the run when it reports a phase.</summary>
    /// <param name="phase">The phase, or a negative number for none.</param>
    /// <param name="cancellation">The source to cancel.</param>
    private sealed class StopAt(int phase, CancellationTokenSource cancellation) : IProgress<PdfOptimizeProgress>
    {
        /// <inheritdoc/>
        public void Report(PdfOptimizeProgress value)
        {
            if ((int)value.Phase == phase)
            {
                cancellation.Cancel();
            }
        }
    }
}
