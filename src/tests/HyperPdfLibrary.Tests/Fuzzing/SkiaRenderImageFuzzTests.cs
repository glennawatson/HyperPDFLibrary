// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks image ownership and the visible rows of unaligned pixel buffers.</summary>
public sealed class SkiaRenderImageFuzzTests
{
    /// <summary>Reading beyond the last scanline fails without writing the missing row or padding.</summary>
    [Test]
    public void MissingScanlinePreservesPadding() => Gen.Byte.Sample(static red =>
    {
        const int stride = sizeof(uint) + 1;
        var layout = new PdfImagePixelLayout(1, 1, PdfImagePixelFormat.Bgra8888);
        using var image = new SkiaRenderBackend().CreateImage(layout, [0, 0, red, byte.MaxValue], sizeof(uint));
        var bytes = new byte[stride * sizeof(ushort)];
        bytes.AsSpan().Fill(byte.MaxValue);
        return !image.CopyPixels(layout with { Height = sizeof(ushort) }, bytes, stride)
            && bytes.AsSpan(0, sizeof(uint)).SequenceEqual(new byte[] { 0, 0, red, byte.MaxValue })
            && !bytes.AsSpan(sizeof(uint)).ContainsAnyExcept(byte.MaxValue);
    });

    /// <summary>An unsupported pixel layout is rejected and a decoder that returns no image transfers no ownership.</summary>
    [Test]
    public void InvalidInputHasNoImage() => Gen.Byte.Sample(static value =>
    {
        using var missing = SkiaRenderImage.TakeOwnership(SKImage.FromEncodedData(new byte[] { value }));
        try
        {
            using var image = new SkiaRenderBackend().CreateImage(new(1, 1, (PdfImagePixelFormat)~value), [value], 1);
            return false;
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return missing is null && exception.ParamName == "layout";
        }
    });
}
