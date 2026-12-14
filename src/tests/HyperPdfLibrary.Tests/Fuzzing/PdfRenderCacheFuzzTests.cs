// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the resources kept and invalidated by a document's render cache.</summary>
public sealed class PdfRenderCacheFuzzTests
{
    /// <summary>The full image's side in pixels before box reduction.</summary>
    private const int FullSide = 2;

    /// <summary>A requested half-resolution JPX image has half-size pixels even when the file has no wavelet levels.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void JpxDisplaySize(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).Sample((sample, wavelet) =>
    {
        var size = JpxImageDecoderTests.Size;
        var bytes = new byte[size.Width * size.Height];
        Array.Fill(bytes, sample);
        var jpx = JpxImageDecoderTests.Encode(bytes, 1, wavelet ? 1 : 0, Jpeg2000AlphaAssociation.None, cancellationToken);
        var stream = CodecTestImages.Image(KnownName.JPXDecode, size, 0, null, jpx);
        using var doc = ManagedTestRegistration.Open(new RenderTestPdf(1, 1).ToBytes(), null);
        var cache = new PdfRenderCache(doc);
        var image = cache.AcquireImage(stream, 1, cancellationToken);
        cache.Close();
        if (image is null)
        {
            return false;
        }

        var rightSize = image.Image.Width == size.Width / FullSide && image.Image.Height == size.Height / FullSide;
        image.Release();
        return rightSize && image.IsDisposed;
    });

    /// <summary>Malformed data, unavailable codecs and a backend that declines an image have distinct cache results.</summary>
    [Test]
    public void DecodeFailureModes() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (sample, accepts, codec) =>
    {
        const string header = "/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8";
        string[] entries = [string.Empty, header, $"{header} /Filter /Vendor", $"{header} /Filter /DCTDecode"];
        bool[] expected = [false, accepts, accepts, codec && accepts];
        var pdf = new RenderTestPdf(1, 1);
        var streams = entries.Select(entry => pdf.AddStream(entry, [sample]));
        pdf.PageEntries = $"/Annots [{string.Join(' ', streams.Select(static id => $"{id} 0 R"))}]";
        using var gate = new ManualResetEventSlim(true);
        using var signal = new SemaphoreSlim(0);
        var backend = new PagePicturesRecordingStallTests.GateBackend(new ManagedRenderBackend(), gate, signal) { AcceptImages = accepts };
        var registration = new PdfRenderBackendRegistration
        {
            Backend = backend,
            UnsupportedImageDecoder = codec ? (_, _) => accepts ? new ManagedRenderImage(1, 1, ImagePixelKind.Gray, [sample], 1) : null : null,
        };
        var services = new PdfDrawingServices(registration);
        using var document = PdfDocumentReader.OpenWith(pdf.ToBytes(), services.PasswordlessOpenOptions);
        var page = PdfDocumentPages.GetPage(document, 0);
        var cache = new PdfRenderCache(document);
        var array = page.Dictionary.GetArray(KnownName.Annots)!;
        for (var i = 0; i < array.Count; i++)
        {
            var image = cache.AcquireImage(array.Get(i).AsStream()!, 1);
            if ((image is not null) != expected[i])
            {
                return false;
            }

            image?.Release();
        }

        cache.Close();
        return cache.Images.Bytes == 0;
    });

    /// <summary>Layer and font changes invalidate recorded paints but preserve parsed dash patterns.</summary>
    [Test]
    public void LayerChangesDropOnlyDependentObjects() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, printing) =>
    {
        using var document = ManagedTestRegistration.Open(new RenderTestPdf(1, 1).ToBytes(), null);
        var cache = new PdfRenderCache(document);
        cache.InvalidateFonts();
        var dict = new PdfDictionary(document.Objects);
        var array = new PdfArray(document.Objects);
        var matrix = Matrix3x2.CreateTranslation(seed, 1);
        var cell = new PatternCell(null, null, new(0, 0, seed, seed), matrix);
        var key = new PatternKey(dict, seed, 0, new(seed, 0, printing), 1);
        var stored = cache.Cells.GetOrCreate(key, cell, static (_, value) => value);
        var paintKey = new PatternPaintKey(cell, matrix);
        var paint = cache.PatternPaints.GetOrCreate(paintKey, cell, static (k, v) => new(v, k.Matrix));
        var matching = new PatternPaintKey(cell, matrix);
        if (matching != paintKey || matching.GetHashCode() != paintKey.GetHashCode() || paintKey == new PatternPaintKey(dict, matrix)
            || paintKey == new PatternPaintKey(cell, Matrix3x2.Identity))
        {
            return false;
        }

        var dashes = cache.Dashes.GetOrCreate(array, seed, static (_, value) => new([value]));
        var mask = new SoftMaskKey(dict, matrix, null, key.Mode);
        _ = cache.SoftMasks.GetOrCreate(mask, 0, static (_, _) => null);
        var name = PdfValue.FromName(KnownName.DeviceRGB);
        var space = cache.GetColorSpace(name, dict);
        _ = cache.GetDefaultColorSpace(array, dict);
        _ = cache.GetColorSpace(PdfValue.FromArray(array), dict);
        _ = cache.Shadings.GetOrCreate(new(dict, null), 0, static (_, _) => null);
        _ = cache.Transfers.GetOrCreate(name, 0, static (_, _) => null);
        _ = cache.Functions.GetOrCreate(name, 0, static (_, _) => null);
        if (stored != cell || paint?.Tile != cell || paint.Matrix != matrix || paint.Shading is not null || !dashes!.Lengths.AsSpan().SequenceEqual([(float)seed]) || space != PdfColorSpace.DeviceRgb)
        {
            return false;
        }

        cache.ObserveLayerVersion(seed + 1);
        cache.AdvanceLayerVersion(seed + 1, seed);
        cache.ObserveLayerVersion(seed);
        if (cache.Cells.Count != 0 || cache.PatternPaints.Count != 0 || cache.SoftMasks.Count != 0 || cache.Shadings.Count != 1 || cache.Dashes.Count != 1)
        {
            return false;
        }

        _ = cache.Fonts;
        _ = cache.Appearances;
        cache.InvalidateFonts();
        cache.Close();
        return cache.Transfers.Count == 0 && cache.Functions.Count == 0 && cache.Dashes.Count == 0 && cache.ColorSpaces.Count == 0 && cache.DefaultSpaces.Count == 0;
    });

    /// <summary>Decoded pixels are shared at a given resolution and closed caches cannot publish a late image.</summary>
    [Test]
    public void ImageCapacityAndLifetime() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, smooth) =>
    {
        var pdf = new RenderTestPdf(1, 1);
        var source = pdf.AddStream($"/Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Interpolate {(smooth ? "true" : "false")}", [value, value, value, value]);
        pdf.PageEntries = $"/Thumb {source} 0 R";
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var stream = PdfDocumentPages.GetPage(document, 0).Dictionary.GetStream(document.Objects.Names.Intern("Thumb"))!;
        var cache = new PdfRenderCache(document) { ImageCapacity = value };
        var full = cache.AcquireImage(stream);
        var reduced = cache.AcquireImage(stream, 1);
        var same = cache.AcquireImage(stream, 1, IccRendering.Default, CancellationToken.None);
        var transferred = cache.AcquireImage(stream, 1, IccRendering.Default, new(new byte[PdfTransfer.Entries * PdfTransfer.Channels]), CancellationToken.None);
        cache.ImageCapacity = 0;
        if (full is null || reduced != same || reduced is null || transferred is null || same!.Image.Width != 1 || full.Image.Width != FullSide || full.Interpolate != smooth)
        {
            return false;
        }

        cache.Close();
        full.Release();
        reduced.Release();
        same.Release();
        transferred.Release();
        var closed = new PdfRenderCache(document);
        closed.Close();
        try
        {
            _ = closed.AcquireImage(stream);
            return false;
        }
        catch (ObjectDisposedException)
        {
            return full.IsDisposed && reduced.IsDisposed && transferred.IsDisposed && cache.Images.Capacity == 0;
        }
    });
}
