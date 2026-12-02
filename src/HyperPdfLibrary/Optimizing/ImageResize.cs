// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace HyperPdfLibrary.Optimizing;

/// <summary>Resizes grey or RGBX samples after the whole-pixel area reduction.</summary>
internal static class ImageResize
{
    /// <summary>Interpolates samples at the centres of the output pixels.</summary>
    /// <param name="source">The packed source pixels.</param>
    /// <param name="size">The source size and layout.</param>
    /// <param name="width">The target width.</param>
    /// <param name="height">The target height.</param>
    /// <param name="output">The span receiving the new pixels.</param>
    /// <param name="cancellationToken">Cancels resizing between rows.</param>
    internal static void Bilinear(ReadOnlySpan<byte> source, PixelSize size, int width, int height, Span<byte> output, CancellationToken cancellationToken)
    {
        var pixelBytes = ImagePixels.PixelBytes(size.Components);
        var sourceStride = size.Width * pixelBytes;
        var targetStride = width * pixelBytes;
        var horizontalScale = (float)size.Width / width;
        var verticalScale = (float)size.Height / height;
        var columns = ArrayPool<AxisSample>.Shared.Rent(width);
        try
        {
            for (var x = 0; x < width; x++)
            {
                columns[x] = Locate(x, horizontalScale, size.Width, pixelBytes);
            }

            for (var y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vertical = Locate(y, verticalScale, size.Height, sourceStride);
                WriteRow(source[vertical.First..], source[vertical.Second..], columns.AsSpan(0, width), output.Slice(y * targetStride, targetStride), pixelBytes, vertical.Fraction);
            }
        }
        finally
        {
            ArrayPool<AxisSample>.Shared.Return(columns);
        }
    }

    /// <summary>Finds the source samples on one axis, extending the edge pixels.</summary>
    /// <param name="target">The output pixel index.</param>
    /// <param name="scale">The source pixels per output pixel.</param>
    /// <param name="length">The length of the source axis.</param>
    /// <param name="step">The number of bytes between source samples.</param>
    /// <returns>The source offsets and the fraction of the second sample.</returns>
    private static AxisSample Locate(int target, float scale, int length, int step)
    {
        const float halfPixel = 0.5F;
        var centre = Math.Clamp(((target + halfPixel) * scale) - halfPixel, 0F, length - 1);
        var first = (int)centre;
        return new(first * step, Math.Min(first + 1, length - 1) * step, centre - first);
    }

    /// <summary>Interpolates one output row.</summary>
    /// <param name="top">The first source row.</param>
    /// <param name="bottom">The second source row.</param>
    /// <param name="columns">The horizontal samples.</param>
    /// <param name="target">The output row.</param>
    /// <param name="pixelBytes">The bytes per pixel.</param>
    /// <param name="vertical">The fraction of the bottom row.</param>
    private static void WriteRow(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, ReadOnlySpan<AxisSample> columns, Span<byte> target, int pixelBytes, float vertical)
    {
        foreach (var column in columns)
        {
            for (var channel = 0; channel < pixelBytes; channel++)
            {
                var first = column.First + channel;
                var second = column.Second + channel;
                var a = float.Lerp(top[first], top[second], column.Fraction);
                var b = float.Lerp(bottom[first], bottom[second], column.Fraction);
                target[channel] = (byte)MathF.Round(float.Lerp(a, b, vertical));
            }

            target = target[pixelBytes..];
        }
    }

    /// <summary>Two sample positions and the fraction of the second along one axis.</summary>
    /// <param name="First">The first offset, in bytes.</param>
    /// <param name="Second">The second offset, in bytes.</param>
    /// <param name="Fraction">The fraction of the second sample.</param>
    private readonly record struct AxisSample(int First, int Second, float Fraction);
}
