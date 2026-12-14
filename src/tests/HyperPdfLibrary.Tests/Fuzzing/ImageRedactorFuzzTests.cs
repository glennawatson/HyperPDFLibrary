// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pixel removal against a complete scan of the original image's pixel centres.</summary>
public sealed class ImageRedactorFuzzTests
{
    /// <summary>The number of rows and columns.</summary>
    private const int Side = 8;

    /// <summary>The offset to a pixel centre.</summary>
    private const float Half = 0.5F;

    /// <summary>The number of generated pixel planes.</summary>
    private const int Samples = 48;

    /// <summary>Failures to decode or invert an image require removal rather than silently retaining its samples.</summary>
    [Test]
    public void UndecodableImagesAreRemoved() =>
        Gen.Byte.Sample(
            static level =>
            {
                using var budget = FuzzInputs.Budget();
                var image = new PdfImageObject();
                PdfImageData?[] unreadable =
                [
                    null,
                    new(1, 1, [], false, false, PdfImageCodec.Unknown),
                    new(0, 1, [], false, false, PdfImageCodec.None),
                    new(1, 0, [], false, false, PdfImageCodec.None),
                ];
                foreach (var data in unreadable)
                {
                    if (ImageRedactor.BlankDecoded(image, data, [], budget.Token) != BlankResult.Removed)
                    {
                        return false;
                    }
                }

                image.Matrix = Matrix3x2.CreateScale(0, level);
                return ImageRedactor.BlankDecoded(image, new(1, 1, [level], true, false, PdfImageCodec.None), [], budget.Token) == BlankResult.Removed;
            },
            iter: Samples);

    /// <summary>A redacted stencil becomes nonpainting. An RGB or gray replacement has zero samples and loses its opacity only when it has a soft mask.</summary>
    [Test]
    public void BlanksCoverageColorAndOpacity() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(Gen.Byte, Gen.OneOf(byte.MinValue, byte.MaxValue)), Gen.Byte).Sample(
            static (stencil, hit, gray, alpha, channel) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var image = new PdfImageObject { Dictionary = new(document.Objects) };
                var component = Math.Min(alpha, channel);
                byte[] pixels = stencil ? [channel] : [gray ? component : (byte)0, component, component, alpha];
                var data = new PdfImageData(1, 1, pixels, stencil, false, PdfImageCodec.None);
                PdfRectangle region = hit ? new(0, 0, 1, 1) : new(-1, -1, 0, 0);
                var result = ImageRedactor.BlankDecoded(image, data, [region], budget.Token);
                if (!hit)
                {
                    return result == BlankResult.Unchanged && image.Replacement is null;
                }

                var samples = image.Replacement!.DecodeToArray();
                if (stencil)
                {
                    return result == BlankResult.Blanked && samples is [0x80];
                }

                var mask = image.Replacement.Dictionary.Get(KnownName.SMask).AsStream();
                return result == BlankResult.Blanked && Array.TrueForAll(samples, static value => value == 0)
                    && (alpha == byte.MaxValue ? mask is null : mask!.DecodeToArray() is [0]);
            },
            iter: Samples);

    /// <summary>Every covered sample is cleared, including when the rectangle extends far beyond integer pixel coordinates.</summary>
    [Test]
    public void ClearsExactlyTheCoveredGraySamples() =>
        Gen.Select(Gen.Byte.Array[Side * Side], Gen.Int[-Side, Side], Gen.Int[-Side, Side], Gen.Bool, Gen.Bool).Sample(
            static (pixels, x, y, rotate, huge) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = StructureDocuments.Open(string.Empty);
                var source = new PdfImageObject { Dictionary = new(document.Objects) };
                source.SetPixels(Side, Side, PdfImagePixelFormat.Gray8, pixels);
                var matrix = rotate ? new Matrix3x2(0, Side, -Side, 0, Side, 0) : Matrix3x2.CreateScale(Side);
                var image = new PdfImageObject { Dictionary = source.Replacement!.Dictionary, Stream = source.Replacement, Matrix = matrix };
                var region = new PdfRectangle(x, y, huge ? float.MaxValue : x + 1, huge ? float.MaxValue : y + 1);
                var expected = (byte[])pixels.Clone();
                var changed = false;
                for (var index = 0; index < pixels.Length; index++)
                {
                    var row = Math.DivRem(index, Side, out var column);
                    var point = Vector2.Transform(new((column + Half) / Side, 1 - ((row + Half) / Side)), matrix);
                    if (point.X < region.Left || point.X > region.Right || point.Y < region.Bottom || point.Y > region.Top)
                    {
                        continue;
                    }

                    changed = true;
                    expected[index] = 0;
                }

                var result = ImageRedactor.Blank(image, [region], null, budget.Token);
                return changed ? result == BlankResult.Blanked && expected.SequenceEqual(image.Replacement!.DecodeToArray()) : result == BlankResult.Unchanged && image.Replacement is null;
            },
            iter: Samples);
}
