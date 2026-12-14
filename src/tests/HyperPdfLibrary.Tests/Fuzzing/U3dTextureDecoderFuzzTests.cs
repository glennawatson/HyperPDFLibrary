// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that texture continuations supply channels only at matching pixel coordinates.</summary>
public sealed class U3dTextureDecoderFuzzTests
{
    /// <summary>The compression code for PNG data.</summary>
    private const byte Png = 2;

    /// <summary>The bit mask for the three colour channels.</summary>
    private const byte Colour = 0x0E;

    /// <summary>The bit mask for the alpha channel.</summary>
    private const byte Alpha = 1;

    /// <summary>The number of channels in a rendered pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The number of generated textures.</summary>
    private const int Samples = 32;

    /// <summary>The width of a row of packed one-bit samples.</summary>
    private const int BitWidth = 8;

    /// <summary>Primary colours and packed bilevel pixels retain their channel order when copied into an RGBA texture.</summary>
    [Test]
    public void ColorAndBilevelPicturesKeepTheirPixels() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Bool).Sample(
            static (red, green, blue, bilevel) =>
            {
                var width = bilevel ? BitWidth : 1;
                var bytes = bilevel ? U3dPng.Bilevel(width, 1, [red]) : U3dPng.Rgb(width, 1, [red, green, blue]);
                var pieces = new U3dTexturePieces("pixels", width + 1, 1, [new(Png, Colour, false)]);
                var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                pieces.Data[0].AddRange(bytes);
                builder.TexturePieces.Add(pieces.Name, pieces);
                var texture = U3dTextureDecoder.Finish(builder).Single();
                if (texture.Width != width || texture.Height != 1 || builder.Problems.Length == 0)
                {
                    return false;
                }

                for (var i = 0; i < width; i++)
                {
                    var bit = (red & (0x80 >> i)) != 0 ? byte.MaxValue : (byte)0;
                    byte[] expected = bilevel ? [bit, bit, bit, byte.MaxValue] : [red, green, blue, byte.MaxValue];
                    if (!texture.Rgba.AsSpan(i * PixelBytes, PixelBytes).SequenceEqual(expected))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>Missing, oversized and unmatched continuations are never attached to other textures.</summary>
    [Test]
    public void ContinuationsRequireADeclaredSlotAndRoom() =>
        Gen.Byte.Sample(
            static value =>
            {
                var builder = new U3dModelBuilder(U3dLimits.Default with { MaxTexturePixels = 1 }, true, CancellationToken.None);
                var pieces = new U3dTexturePieces("A", 1, 1, [new(Png, Colour, false)]);
                builder.TexturePieces.Add(pieces.Name, pieces);
                U3dTextureDecoder.ReadContinuation(ReadOnlyMemory<byte>.Empty, builder);
                U3dTextureDecoder.ReadContinuation(new U3dValueWriter(true).String("B").U32(0).U8(value).ToArray(), builder);
                U3dTextureDecoder.ReadContinuation(new U3dValueWriter(true).String("A").U32(1).U8(value).ToArray(), builder);
                U3dTextureDecoder.ReadContinuation(new U3dValueWriter(true).String("A").U32(0).U32(value).U8(value).ToArray(), builder);
                return pieces.Data[0].Count == 0 && !U3dTextureDecoder.Finish(builder).Single().IsDecoded && builder.Problems.Length > 0;
            },
            iter: Samples);

    /// <summary>External images and unsupported or unreadable local files leave the material without a decoded texture.</summary>
    [Test]
    public void UnsupportedPicturesReportTheFailure() =>
        Gen.Byte.Sample(
            static value =>
            {
                U3dContinuationImage[] images = [new(Png, Colour, true), new(1, Colour, false), new(Png, Colour, false), new(PixelBytes, Colour, false)];
                foreach (var image in images)
                {
                    var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                    var pieces = new U3dTexturePieces("image", 1, 1, [image]);
                    pieces.Data[0].AddRange([0x89, 0x50, 0x4E, 0x47, value]);
                    builder.TexturePieces.Add(pieces.Name, pieces);
                    if (U3dTextureDecoder.Finish(builder).Single().IsDecoded || builder.Problems.Length == 0)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>An alpha strip running in the wrong direction is not applied, even when it has the same number of pixels.</summary>
    [Test]
    public void OnlyMatchingPicturesSupplyAlpha() =>
        Gen.Byte.Array[PixelBytes, Samples].Sample(
            static alpha =>
            {
                using var budget = FuzzInputs.Budget();
                var width = alpha.Length;
                var pixels = new byte[width * PixelBytes];
                var colour = U3dPng.Rgba(width, 1, pixels);
                foreach (var transpose in new[] { false, true })
                {
                    var writer = new U3dFileWriter(false);
                    const string name = "strip";
                    var file = writer.Add(writer.TextureDeclaration(name, (uint)width, 1, new U3dImageSpec(Png, Colour, false), new U3dImageSpec(Png, Alpha, false)))
                        .Add(writer.TextureContinuation(name, 0, colour))
                        .Add(writer.TextureContinuation(name, 1, transpose ? U3dPng.Gray(1, width, alpha) : U3dPng.Gray(width, 1, alpha)))
                        .ToArray();
                    var model = U3dModelReader.Read(file, U3dLimits.Default, budget.Token);
                    var texture = model.Textures.Single();
                    if (!texture.IsDecoded || texture.Width != width || texture.Height != 1 || model.IsComplete == transpose)
                    {
                        return false;
                    }

                    for (var x = 0; x < width; x++)
                    {
                        if (texture.Rgba[((x + 1) * PixelBytes) - 1] != (transpose ? byte.MaxValue : alpha[x]))
                        {
                            return false;
                        }
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A URL list cut short during its first name cannot be interpreted as a complete declaration.</summary>
    [Test]
    public void RejectsTruncatedExternalNames() =>
        Gen.Byte.Sample(static suffix =>
        {
            var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
            var data = new U3dValueWriter(true).String("skin").U32(1).U32(1).U8(Colour).U32(1)
                .U8(Png).U8(Colour).U16(1).U32(PixelBytes).U16(PixelBytes).U8(suffix).ToArray();
            U3dTextureDecoder.ReadDeclaration(data, builder);
            return builder.TexturePieces.Count == 0 && builder.Problems.Length > 0;
        });

    /// <summary>A cancelled image decode propagates the cancellation, rather than recording a damaged texture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CancelledDecodeDoesNotBecomeADamagedPicture() =>
        Gen.Byte.SampleAsync(
            static async grey =>
            {
                using var source = new CancellationTokenSource();
                var builder = new U3dModelBuilder(U3dLimits.Default, true, source.Token);
                var pieces = new U3dTexturePieces("Grey texture", 1, 1, [new(Png, Colour, false)]);
                pieces.Data[0].AddRange(U3dPng.Gray(1, 1, [grey]));
                builder.TexturePieces.Add(pieces.Name, pieces);
                await source.CancelAsync();
                await Assert.That(() => U3dTextureDecoder.Finish(builder)).Throws<OperationCanceledException>();
                await Assert.That(builder.Problems).IsEmpty();
            },
            iter: Samples);
}
