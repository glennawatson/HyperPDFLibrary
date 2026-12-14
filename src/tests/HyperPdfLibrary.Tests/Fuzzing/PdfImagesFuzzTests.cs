// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that annotation images store unassociated RGB and a soft mask only when needed.</summary>
public sealed class PdfImagesFuzzTests
{
    /// <summary>The channels in a source pixel.</summary>
    private const int Channels = 4;

    /// <summary>The red channel's offset in BGRA.</summary>
    private const int Red = 2;

    /// <summary>The maximum number of generated pixels.</summary>
    private const int MaxPixels = 32;

    /// <summary>The RGB and soft-mask streams reconstruct the original pixels, including any pixels with zero opacity.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task ColorAndAlphaStreamsPreserveBgra() =>
        Gen.Select(Gen.Byte.Array[Channels, Channels * MaxPixels], Gen.Bool).SampleAsync(
            static async (source, opaque) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var count = source.Length / Channels;
                var expectedRgb = new List<byte>();
                var expectedAlpha = new List<byte>();
                for (var i = 0; i < count; i++)
                {
                    var pixel = source.AsSpan(i * Channels, Channels);
                    if (opaque)
                    {
                        pixel[^1] = byte.MaxValue;
                    }

                    expectedRgb.Add(pixel[Red]);
                    expectedRgb.Add(pixel[1]);
                    expectedRgb.Add(pixel[0]);
                    expectedAlpha.Add(pixel[^1]);
                }

                var store = document.Objects;
                await Assert.That(() => PdfImages.AddBgraImage(store, [], count, 1)).Throws<ArgumentException>();
                var id = PdfImages.AddBgraImage(store, source, count, 1);
                var image = StoreReading.GetObject(store, id).AsStream()!;
                await Assert.That(expectedRgb.SequenceEqual(image.DecodeToArray())).IsTrue();
                var mask = image.Dictionary.GetStream(KnownName.SMask);
                await Assert.That(mask is null).IsEqualTo(expectedAlpha.TrueForAll(static alpha => alpha == byte.MaxValue));
                if (mask is not null)
                {
                    await Assert.That(expectedAlpha.SequenceEqual(mask.DecodeToArray())).IsTrue();
                }
            },
            iter: MaxPixels);
}
