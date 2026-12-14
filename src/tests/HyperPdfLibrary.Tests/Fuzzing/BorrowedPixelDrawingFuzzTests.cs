// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the idle, drawing and disposed states of a reusable caller-buffer surface.</summary>
public sealed class BorrowedPixelDrawingFuzzTests
{
    /// <summary>A caller keeps its painted bytes after detaching; the holder cannot be closed or reused during the draw.</summary>
    [Test]
    public void ActivePixelsAreReleasedBeforeClose() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (blue, grayscale) =>
    {
        using var surface = new RenderSurface();
        if (grayscale && !ReferenceEquals(surface.GrayPaint, surface.GrayPaint))
        {
            return false;
        }

        var bytes = new byte[sizeof(uint)];
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            BorrowedPixelDrawing.CheckAvailable(surface);
            if (!BorrowedPixelDrawing.Attach(surface, new(bytes, 1, 1, sizeof(uint)), pin.AddrOfPinnedObject()))
            {
                return false;
            }

            try
            {
                surface.Canvas.Clear(new(0, 0, blue));
                BorrowedPixelDrawing.Close(surface);
                return false;
            }
            catch (InvalidOperationException)
            {
                if (surface.IsDisposed)
                {
                    return false;
                }
            }
            finally
            {
                BorrowedPixelDrawing.Detach(surface);
            }
        }
        finally
        {
            pin.Free();
        }

        BorrowedPixelDrawing.CheckAvailable(surface);
        BorrowedPixelDrawing.Close(surface);
        try
        {
            BorrowedPixelDrawing.CheckAvailable(surface);
            return false;
        }
        catch (ObjectDisposedException)
        {
            return bytes[0] == blue && bytes[^1] == byte.MaxValue && surface.IsDisposed;
        }
    });
}
