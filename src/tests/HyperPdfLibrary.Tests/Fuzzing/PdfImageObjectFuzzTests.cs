// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks replacing inline and stored images and reading the replacement from the page.</summary>
public sealed class PdfImageObjectFuzzTests
{
    /// <summary>The components in an RGB pixel.</summary>
    private const int Channels = 3;

    /// <summary>The number of generated images.</summary>
    private const int Samples = 32;

    /// <summary>The last successful replacement wins, whether it supplied pixels, a stencil or an existing image.</summary>
    [Test]
    public void LastReplacementDeterminesPixelsAndMask() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte, Gen.Bool).Sample(
            static (inline, rgb, value, stencil) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
                var content = PdfPageContentReader.Read(doc, 0);
                var image = content.Objects.OfType<PdfImageObject>().Single(i => i.IsInline == inline);
                if (image.Kind != PdfPageObjectKind.Image || image.GetRawData().Length == 0 || image.GetDecodedData().Length == 0
                    || image.DecodePixels(content.Resources) is null || image.DecodeCompactPixels(content.Resources) is null)
                {
                    return false;
                }

                var stored = content.Objects.OfType<PdfImageObject>().Single(static i => !i.IsInline);
                var id = content.Resources!.GetDictionary(KnownName.XObject)!.GetRaw(stored.Name).AsReference();
                var pixels = new byte[rgb ? Channels : 1];
                Array.Fill(pixels, value);
                var format = rgb ? PdfImagePixelFormat.Rgb24 : PdfImagePixelFormat.Gray8;
                image.SetPixels(1, 1, format, pixels);
                image.ReplaceWithImage(id);
                if (!image.IsModified || image.Replacement is not null || image.ReplacementImage != id)
                {
                    return false;
                }

                if (stencil)
                {
                    image.SetStencilCoverage(1, 1, [value]);
                }
                else
                {
                    image.SetPixels(1, 1, format, pixels, [value]);
                }

                PdfPageContentApplication.Apply(content);
                var after = PdfPageContentReader.Read(doc, 0).Objects.OfType<PdfImageObject>().ElementAt(inline ? 1 : 0);
                const byte highBit = 0x80;
                if (stencil)
                {
                    return after.IsMask && after.BitsPerComponent == 1 && after.GetDecodedData().AsSpan().SequenceEqual([(byte)(value < highBit ? highBit : 0)]);
                }

                return after.Width == 1 && after.Height == 1 && !after.IsInline && !after.IsMask && after.GetDecodedData().AsSpan().SequenceEqual(pixels)
                    && after.Dictionary.GetStream(KnownName.SMask)!.DecodeToArray().AsSpan().SequenceEqual([value]);
            },
            iter: Samples);

    /// <summary>An invalid pixel buffer or pixel format cannot discard an existing replacement.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task InvalidPixelChangesPreserveThePreviousImage() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(static async (value, unknown) =>
        {
            var image = new PdfImageObject { Dictionary = new(null) };
            var decode = PdfArray.FromNumbers(null, [1, 0]);
            var inverted = ImageStreams.CreateStencil(null, 1, 1, [value], decode);
            await Assert.That(inverted.Dictionary.GetArray(KnownName.Decode)).IsSameReferenceAs(decode);
            image.SetPixels(1, 1, PdfImagePixelFormat.Gray8, [value]);
            var previous = image.Replacement;
            await Assert.That(() => image.SetPixels(1, 1, unknown ? PdfImagePixelFormat.None : (PdfImagePixelFormat)(-1), [value])).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => image.SetPixels(1, 1, PdfImagePixelFormat.Rgb24, [value])).Throws<ArgumentException>();
            await Assert.That(() => image.SetPixels(1, 1, PdfImagePixelFormat.Gray8, [value], [value, value])).Throws<ArgumentException>();
            await Assert.That(() => image.SetStencilCoverage(1, 1, [])).Throws<ArgumentException>();
            await Assert.That(() => image.ReplaceWithImage(default)).Throws<ArgumentException>();
            await Assert.That(ReferenceEquals(image.Replacement, previous)).IsTrue();
        });
}
