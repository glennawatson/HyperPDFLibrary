// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Render.Managed.Pictures;

/// <summary>
/// Paints with a tiling pattern. One period of the pattern is drawn once into a small layer at the size it has on the device, and
/// each pixel then reads the layer at its place within the period. The layer is kept while the same pattern is used at the same size.
/// </summary>
[DebuggerDisplay("TileShader: {_cell.Width}x{_cell.Height}")]
internal sealed class TileShader : IDisposable
{
    /// <summary>The largest byte, which stands for one.</summary>
    private const uint Full = 255;

    /// <summary>The centre of a pixel.</summary>
    private const float Half = 0.5F;

    /// <summary>The largest side of the layer one period is drawn into.</summary>
    private const int MaxCellPixels = 2048;

    /// <summary>The smallest period that is drawn, in the pattern's units.</summary>
    private const float Tiny = 1E-6F;

    /// <summary>The samples per axis used for a small period with fractional device pixels.</summary>
    private const int SampleGrid = 4;

    /// <summary>The largest device period where extra samples are needed to keep repeated cells from aliasing.</summary>
    private const int SmallPeriod = 8;

    /// <summary>The number of bits per colour channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>One period of the pattern.</summary>
    private readonly RasterLayer _cell = new();

    /// <summary>The width and height stored inside the period.</summary>
    private Vector2 _extent;

    /// <summary>Whether each output pixel averages more than one sample.</summary>
    private bool _filter;

    /// <summary>The canvas the period is drawn with, made the first time a pattern is used.</summary>
    private RasterCanvas? _canvas;

    /// <summary>The pattern the layer holds.</summary>
    private ManagedPicture? _drawn;

    /// <summary>The period of the pattern, in the pattern's space.</summary>
    private PdfRect _tile;

    /// <summary>The matrix from device pixels to the pattern's space.</summary>
    private Matrix3x2 _toPattern;

    /// <summary>How opaque the paint is, where 255 is fully.</summary>
    private uint _alpha;

    /// <inheritdoc/>
    public void Dispose()
    {
        _cell.Dispose();
        _canvas?.Dispose();
        _drawn = null;
    }

    /// <summary>Turns a length on the device into a number of pixels for the layer.</summary>
    /// <param name="length">The length in device pixels.</param>
    /// <returns>The pixels, at least one and no more than the layer may have.</returns>
    internal static int PixelsOf(float length) => (int)Math.Clamp(MathF.Ceiling(length), 1, MaxCellPixels);

    /// <summary>Sets what the shader paints, drawing one period of the pattern when the layer does not hold it already.</summary>
    /// <param name="picture">The pattern's period, with the copies of the cell that reach into it.</param>
    /// <param name="tile">The period, in the pattern's space.</param>
    /// <param name="toDevice">The matrix from the pattern's space to device pixels.</param>
    /// <param name="alpha">How opaque the paint is, where 255 is fully.</param>
    /// <returns><see langword="false"/> when the pattern has no size or its matrix cannot be inverted, so nothing is painted.</returns>
    internal bool Set(ManagedPicture picture, PdfRect tile, Matrix3x2 toDevice, uint alpha)
    {
        var width = MathF.Abs(tile.Right - tile.Left);
        var height = MathF.Abs(tile.Bottom - tile.Top);
        if (width < Tiny || height < Tiny || !double.IsFinite((double)width + height) || !Matrix3x2.Invert(toDevice, out _toPattern))
        {
            return false;
        }

        if (!double.IsFinite((double)_toPattern.M11 + _toPattern.M12 + _toPattern.M21 + _toPattern.M22 + _toPattern.M31 + _toPattern.M32))
        {
            return false;
        }

        var horizontalScale = float.Hypot(toDevice.M11, toDevice.M12);
        var verticalScale = float.Hypot(toDevice.M21, toDevice.M22);
        var periodPixelsAcross = width * horizontalScale;
        var periodPixelsDown = height * verticalScale;
        _filter = NeedsFilter(periodPixelsAcross) || NeedsFilter(periodPixelsDown);
        var detail = _filter ? SampleGrid : 1;
        var extent = ContentExtent(picture, new(width, height), Math.Max(periodPixelsAcross, periodPixelsDown));
        var across = PixelsOf(extent.X * horizontalScale * detail);
        var down = PixelsOf(extent.Y * verticalScale * detail);
        _alpha = alpha;
        if (CanReuse(picture, tile, extent, across, down))
        {
            return true;
        }

        _tile = tile;
        _extent = extent;
        _drawn = picture;
        _cell.Resize(across, down);
        _cell.Fill(0);
        var canvas = _canvas ??= new();
        canvas.Begin(_cell);
        picture.Draw(canvas, Matrix3x2.CreateTranslation(-MathF.Min(tile.Left, tile.Right), -MathF.Min(tile.Top, tile.Bottom)) * Matrix3x2.CreateScale(across / extent.X, down / extent.Y));
        return true;
    }

    /// <summary>Works out the colours of a run of pixels on one line.</summary>
    /// <param name="x">The first pixel of the run, in device pixels.</param>
    /// <param name="y">The line, in device pixels.</param>
    /// <param name="output">Receives the premultiplied colour of each pixel of the run.</param>
    internal void Shade(int x, int y, Span<uint> output)
    {
        var period = new Vector2(MathF.Abs(_tile.Right - _tile.Left), MathF.Abs(_tile.Bottom - _tile.Top));
        var origin = new Vector2(MathF.Min(_tile.Left, _tile.Right), MathF.Min(_tile.Top, _tile.Bottom));
        var position = Vector2.Transform(new(x + Half, y + Half), _toPattern) - origin;
        var step = new Vector2(_toPattern.M11, _toPattern.M12);
        for (var i = 0; i < output.Length; i++)
        {
            var pixel = _filter ? Average(position, period, step) : Read(position, period);
            output[i] = _alpha == Full ? pixel : SpanBlender.Scale(pixel, _alpha);
            position += step;
        }
    }

    /// <summary>Gets the portion of a period worth storing.</summary>
    /// <param name="picture">The pattern period recording.</param>
    /// <param name="period">The size of the full period in pattern units.</param>
    /// <param name="largestSide">The longest side of the period in device pixels.</param>
    /// <returns>The size of the stored region in pattern units.</returns>
    private static Vector2 ContentExtent(ManagedPicture picture, Vector2 period, float largestSide)
    {
        // The unpainted gap in a large period needs no storage, and must not shrink the marks in its corner.
        return largestSide > MaxCellPixels && picture.TileContentBounds is { } content
            ? new(Math.Max(Tiny, content.Right - content.Left), Math.Max(Tiny, content.Bottom - content.Top))
            : period;
    }

    /// <summary>Checks for small repeated steps that would otherwise snap to whole pixels at uneven intervals.</summary>
    /// <param name="pixels">The step in device pixels.</param>
    /// <returns>Whether to filter it.</returns>
    private static bool NeedsFilter(float pixels) => pixels is > 1F and < SmallPeriod && MathF.Abs(pixels - MathF.Round(pixels)) > Tiny;

    /// <summary>Checks whether the cached layer holds the period at the requested size.</summary>
    /// <param name="picture">The period recording.</param>
    /// <param name="tile">The full period.</param>
    /// <param name="extent">The stored extent.</param>
    /// <param name="across">The stored width in pixels.</param>
    /// <param name="down">The stored height in pixels.</param>
    /// <returns>Whether the cached layer can be reused.</returns>
    private bool CanReuse(ManagedPicture picture, PdfRect tile, Vector2 extent, int across, int down) =>
        ReferenceEquals(_drawn, picture) && _tile == tile && _extent == extent && _cell.Width == across && _cell.Height == down;

    /// <summary>Reads a pixel inside one period, with the gap outside its painted extent left clear.</summary>
    /// <param name="position">The position in pattern units.</param>
    /// <param name="period">The full period in pattern units.</param>
    /// <returns>The premultiplied colour.</returns>
    private uint Read(Vector2 position, Vector2 period)
    {
        var phase = position / period;
        var within = (phase - new Vector2(MathF.Floor(phase.X), MathF.Floor(phase.Y))) * period;
        if (!(within.X < _extent.X && within.Y < _extent.Y))
        {
            return 0;
        }

        var column = Math.Min((int)(within.X / _extent.X * _cell.Width), _cell.Width - 1);
        var row = Math.Min((int)(within.Y / _extent.Y * _cell.Height), _cell.Height - 1);
        return _cell.Row(row)[column];
    }

    /// <summary>Averages the samples covered by one pixel when a small cell does not align with the device grid.</summary>
    /// <param name="position">The centre of the device pixel in pattern units.</param>
    /// <param name="period">The full period in pattern units.</param>
    /// <param name="horizontal">The move of one device pixel horizontally.</param>
    /// <returns>The premultiplied average.</returns>
    private uint Average(Vector2 position, Vector2 period, Vector2 horizontal)
    {
        const uint mask = 0x00FF00FF;
        const uint count = SampleGrid * SampleGrid;
        var vertical = new Vector2(_toPattern.M21, _toPattern.M22);
        uint even = 0;
        uint odd = 0;
        for (var row = 0; row < SampleGrid; row++)
        {
            var start = position + (vertical * (((row + Half) / SampleGrid) - Half));
            for (var column = 0; column < SampleGrid; column++)
            {
                var pixel = Read(start + (horizontal * (((column + Half) / SampleGrid) - Half)), period);
                even += pixel & mask;
                odd += (pixel >> ChannelBits) & mask;
            }
        }

        return ((even / count) & mask) | (((odd / count) & mask) << ChannelBits);
    }
}
