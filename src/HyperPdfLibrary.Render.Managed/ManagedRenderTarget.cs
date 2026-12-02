// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Render.Managed;

/// <summary>
/// A managed drawing target backed by caller-owned premultiplied BGRA memory.
/// Do not reuse the buffer before the draw returns.
/// </summary>
[DebuggerDisplay("ManagedRenderTarget: {Width}x{Height}")]
public sealed class ManagedRenderTarget : IPdfRenderTarget
{
    /// <summary>The caller's pixel memory.</summary>
    private readonly Memory<byte> _pixels;

    /// <summary>The distance between row starts.</summary>
    private readonly int _stride;

    /// <summary>Whether this target has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="ManagedRenderTarget"/> class without copying the pixels.</summary>
    /// <param name="pixels">The caller-owned pixel memory.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="stride">The bytes between row starts, including padding.</param>
    /// <exception cref="ArgumentException">The dimensions or stride do not fit the memory.</exception>
    public ManagedRenderTarget(Memory<byte> pixels, int width, int height, int stride)
    {
        if (!new PdfTileTarget(pixels.Span, width, height, stride).IsValid)
        {
            throw new ArgumentException("The dimensions and stride must fit the pixel memory.", nameof(pixels));
        }

        _pixels = pixels;
        _stride = stride;
        Width = width;
        Height = height;
    }

    /// <inheritdoc/>
    public int Width { get; }

    /// <inheritdoc/>
    public int Height { get; }

    /// <inheritdoc/>
    public bool IsValid => Volatile.Read(ref _disposed) == 0;

    /// <summary>Gets the pixels for the duration of a synchronous draw.</summary>
    internal PdfTileTarget Tile => new(_pixels.Span, Width, Height, _stride);

    /// <summary>Invalidates the target without disposing the caller's memory.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Interlocked.Exchange(ref _disposed, 1);
}
