// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the lifetimes of owned Skia resources and of temporary drawing leases.</summary>
public sealed class SkiaResourcesFuzzTests
{
    /// <summary>Once disposed, a drawing resource no longer lends a native object, even if released twice.</summary>
    [Test]
    public void DisposedResourcesRejectAccess() => Gen.Byte.Sample(static level =>
    {
        var backend = new SkiaRenderBackend();
        using var device = backend.CreatePictureDevice(new(0, 0, 1, 1));
        using var picture = device.Finish();
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [level], 1);
        using var shader = backend.CreateImageShader(image, PdfShaderTileMode.Clamp, PdfShaderTileMode.Clamp, false, System.Numerics.Matrix3x2.Identity);
        using var vertices = backend.CreateVertices([default, new(1, 0), new(0, 1)], [PdfColor.White, PdfColor.White, PdfColor.White]);
        foreach (var resource in new IDisposable[] { picture, image, shader, vertices })
        {
            resource.Dispose();
        }

        return Disposed(() => SkiaResources.Picture(picture)) && Disposed(() => SkiaResources.Image(image))
            && Disposed(() => SkiaResources.Shader(shader)) && Disposed(() => SkiaResources.Vertices(vertices));
    });

    /// <summary>A borrowed path stays in the cache, while an owned path is released with its lease.</summary>
    [Test]
    public void LeasesReleaseOnlyOwnedObjects() => Gen.Byte.Sample(static level =>
    {
        using var path = new SKPath { FillType = (level & 1) == 0 ? SKPathFillType.Winding : SKPathFillType.EvenOdd };
        new GlyphPathLease(path, false).Dispose();
        if (path.Handle == 0)
        {
            return false;
        }

        new GlyphPathLease(path, true).Dispose();
        return path.Handle == 0;
    });

    /// <summary>Keys share a cached shader only for the same source instance and transform.</summary>
    [Test]
    public void KeysCompareIdentityAndTransform() => Gen.Byte.Sample(static shift =>
    {
        var first = new object();
        var second = new object();
        var id = SKMatrix.Identity;
        var key = new ShaderKey(first, id);
        var copy = new ShaderKey(first, id);
        return key == copy && key.GetHashCode() == copy.GetHashCode() && key != new ShaderKey(second, id)
            && key != new ShaderKey(first, SKMatrix.CreateTranslation(shift + 1, 0));
    });

    /// <summary>Checks whether a resource rejects access after disposal.</summary>
    /// <param name="access">The native accessor.</param>
    /// <returns>Whether the resource rejected access.</returns>
    private static bool Disposed(Action access)
    {
        try
        {
            access();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }
}
