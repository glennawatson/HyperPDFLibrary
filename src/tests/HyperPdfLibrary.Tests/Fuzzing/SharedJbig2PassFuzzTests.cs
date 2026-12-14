// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that 1-bit images are only rewritten with a shared dictionary when they are plain images and it is smaller.</summary>
public sealed class SharedJbig2PassFuzzTests
{
    /// <summary>The number of generated documents to code.</summary>
    private const int Samples = 300;

    /// <summary>The number of generated documents of plain pages; each has a lossy mode one time in a few.</summary>
    private const int CleanSamples = 60;

    /// <summary>The object number of the first image.</summary>
    private const int FirstImage = 3;

    /// <summary>The most images in one document.</summary>
    private const int MostImages = 5;

    /// <summary>The largest glyph scale.</summary>
    private const int MostScale = 3;

    /// <summary>The most stray pixels on a page.</summary>
    private const int MostStray = 40;

    /// <summary>One roll in this many, plus one, makes an image awkward.</summary>
    private const int Rarely = 5;

    /// <summary>Divides data in two.</summary>
    private const int Halves = 2;

    /// <summary>Gets the image dictionary entries that change how an image is treated.</summary>
    private static readonly string[] Extras =
    [
        "/SMask 3 0 R",
        "/Mask 4 0 R",
        "/Mask [0 0]",
        "/Filter /DCTDecode",
        "/Filter /JPXDecode",
        "/Filter /JBIG2Decode",
        "/Filter /Crypt",
        "/Filter /FlateDecode",
        "/Filter /CCITTFaxDecode",
    ];

    /// <summary>The page sides: none, one pixel, too small for text and a page of text.</summary>
    private static readonly int[] Sides = [0, 1, 32, 256, 320];

    /// <summary>No image in another coding is rewritten with the shared dictionary.</summary>
    [Test]
    public void OnlyPlainImagesShareADictionary()
    {
        var rarely = Gen.Int[0, Rarely].Select(static roll => roll == 0);
        var extra = Gen.Select(rarely, Gen.OneOf(Extras)).Select(static (awkward, entries) => awkward ? entries : string.Empty);
        var image = Gen.Select(Gen.OneOf(Sides), Gen.Int[1, MostScale], Gen.Int[0, MostStray], extra, rarely)
            .Select(static (side, scale, stray, entries, cut) => new Picture(side, scale, stray, entries, cut));
        Gen.Select(image.Array[0, MostImages], Gen.Enum<PdfJbig2Mode>(), Gen.Bool).Sample(Code, iter: Samples);
    }

    /// <summary>Plain pages of text that differ by stray pixels are all moved to the shared dictionary, or none is.</summary>
    [Test]
    public void PlainPagesAreSharedTogetherOrNotAtAll() =>
        Gen.Select(Gen.Int[1, MostScale], Gen.Int[0, MostStray].Array[Halves, MostImages], Gen.Enum<PdfJbig2Mode>()).Sample(
            static (scale, strays, mode) =>
            {
                Picture[] pictures = [.. strays.Select(stray => new Picture(Sides[^1], scale, stray, string.Empty, false))];
                using var document = PdfDocumentReader.Open(Build(pictures), null);
                var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
                for (var i = 0; i < pictures.Length; i++)
                {
                    scanner.Images[FirstImage + i] = ImageUse.Unseen;
                }

                SharedJbig2Pass.Run(document.Objects, scanner, mode, new(), CancellationToken.None);
                scanner.Return();
                var shared = Enumerable.Range(FirstImage, pictures.Length).Count(number => IsShared(document, number));
                return shared == 0 || shared == pictures.Length;
            },
            iter: CleanSamples);

    /// <summary>Determines whether an image was moved to the shared dictionary.</summary>
    /// <param name="document">The document.</param>
    /// <param name="number">The image's object number.</param>
    /// <returns><see langword="true"/> when it names the shared globals.</returns>
    private static bool IsShared(PdfDocument document, int number) =>
        StoreReading.GetObject(document.Objects, new(number, 0)).AsStream()!.Dictionary.GetDictionary(KnownName.DecodeParms)?.ContainsKey(KnownName.JBIG2Globals) == true;

    /// <summary>Codes a generated document and checks what was rewritten.</summary>
    /// <param name="pictures">The images.</param>
    /// <param name="mode">The JBIG2 mode.</param>
    /// <param name="stray">Whether an object that is no image is also listed as drawn.</param>
    /// <returns><see langword="true"/> when no image in another coding was rewritten.</returns>
    private static bool Code(Picture[] pictures, PdfJbig2Mode mode, bool stray)
    {
        using var document = PdfDocumentReader.Open(Build(pictures), null);
        var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
        for (var i = 0; i < pictures.Length; i++)
        {
            scanner.Images[FirstImage + i] = ImageUse.Unseen;
        }

        if (stray)
        {
            scanner.Images[1] = ImageUse.Unseen;
        }

        SharedJbig2Pass.Run(document.Objects, scanner, mode, new(), CancellationToken.None);
        scanner.Return();
        var sound = true;
        for (var i = 0; i < pictures.Length; i++)
        {
            sound &= !IsShared(document, FirstImage + i) || !IsOtherCoding(pictures[i].Extra);
        }

        return sound;
    }

    /// <summary>Determines whether an image is already in a coding the pass leaves alone.</summary>
    /// <param name="extra">The image's further entries.</param>
    /// <returns><see langword="true"/> for JPEG, JPEG 2000, JBIG2 and encrypted data.</returns>
    private static bool IsOtherCoding(string extra) =>
        extra is "/Filter /DCTDecode" or "/Filter /JPXDecode" or "/Filter /JBIG2Decode" or "/Filter /Crypt";

    /// <summary>Builds a document holding the images.</summary>
    /// <param name="pictures">The images.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Picture[] pictures)
    {
        List<string> objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 0 /Kids [] >>"];
        foreach (var picture in pictures)
        {
            var side = Math.Max(1, picture.Side);
            var data = BilevelTestPages.Text(new(side, side), new(picture.Scale, 1, picture.Stray));
            var entries = string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XObject /Subtype /Image /Width {picture.Side} /Height {picture.Side} /BitsPerComponent 1 /ColorSpace /DeviceGray {picture.Extra}");
            objects.Add(MiniPdf.Stream(entries, Encoding.Latin1.GetString(picture.Short ? data.AsSpan(0, data.Length / Halves) : data)));
        }

        return MiniPdf.Build([.. objects]);
    }

    /// <summary>One generated image.</summary>
    /// <param name="Side">The declared width and height.</param>
    /// <param name="Scale">The glyph scale.</param>
    /// <param name="Stray">The stray pixels.</param>
    /// <param name="Extra">Further dictionary entries.</param>
    /// <param name="Short">Whether the data is cut short.</param>
    private sealed record Picture(int Side, int Scale, int Stray, string Extra, bool Short);
}
