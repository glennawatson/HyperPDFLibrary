// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the image operands and the decoded samples supplied to a PostScript interpreter.</summary>
public sealed class PostScriptImagesFuzzTests
{
    /// <summary>The middle gray value, where a mask pixel switches on.</summary>
    private const byte MaskThreshold = 128;

    /// <summary>Samples supplied to a colour image operator per pixel.</summary>
    private const int RgbChannels = 3;

    /// <summary>A stencil uses one high-order bit; a colour image composites premultiplied channels onto white.</summary>
    [Test]
    public void SamplesSurvivePostScriptImageEncoding() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (gray, mask, smooth) =>
        {
            using var image = new SinglePixel(1, 1, gray, true);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var state = new GraphicsState();
            var device = new PostScriptContentDevice(new(output));
            device.DrawImage(image, mask, smooth, ref state);
            if (device.Skipped != 0)
            {
                return false;
            }

            var lines = output.ToString().Split('\n');
            var interpolation = smooth ? "/Interpolate true" : "/Interpolate false";
            var token = mask ? "imagemask" : interpolation;
            var expected = mask ? new[] { gray >= MaskThreshold ? MaskThreshold : (byte)0 } : Enumerable.Repeat(gray, RgbChannels).ToArray();
            return lines[0].Contains(token, StringComparison.Ordinal) && DecodesTo(lines[1], expected);
        });

    /// <summary>Unreadable images and dimensions that cannot fit the destination are skipped before any output.</summary>
    [Test]
    public void UnreadableImagesLeaveNoOperands() =>
        Gen.Select(Gen.OneOf(0, 1, int.MaxValue), Gen.OneOf(0, 1, int.MaxValue), Gen.Bool).Sample(static (width, height, mask) =>
        {
            using var image = new SinglePixel(width, height, 0, false);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var state = new GraphicsState();
            var device = new PostScriptContentDevice(new(output));
            device.DrawImage(image, mask, false, ref state);
            return device.Skipped == 1 && output.GetStringBuilder().Length == 0;
        });

    /// <summary>Runs both declared PostScript filters and checks their output.</summary>
    /// <param name="line">The encoded data for a single pixel.</param>
    /// <param name="expected">The expected samples or bit mask.</param>
    /// <returns>Whether the samples match.</returns>
    private static bool DecodesTo(string line, byte[] expected)
    {
        var compressed = default(PooledBuffer);
        var pixels = default(PooledBuffer);
        try
        {
            return SpanFilterCoding.DecodeAscii85(Encoding.ASCII.GetBytes(line), ref compressed, CancellationToken.None)
                && ZLibCodec.Decompress(compressed.WrittenSpan, false, ref pixels, CancellationToken.None)
                && pixels.WrittenSpan.SequenceEqual(expected);
        }
        finally
        {
            pixels.Dispose();
            compressed.Dispose();
        }
    }

    /// <summary>A backend that supplies one opaque gray pixel or declines a read.</summary>
    /// <param name="width">The reported width.</param>
    /// <param name="height">The reported height.</param>
    /// <param name="gray">The sample value.</param>
    /// <param name="readable">Whether the sample can be read.</param>
    internal sealed class SinglePixel(int width, int height, byte gray, bool readable) : IPdfRenderImage
    {
        /// <summary>Bytes in the backend's premultiplied pixel.</summary>
        private const int Channels = 4;

        /// <inheritdoc/>
        public int Width => width;

        /// <inheritdoc/>
        public int Height => height;

        /// <inheritdoc/>
        public uint ImageId => 1;

        /// <inheritdoc/>
        public long PixelBytes => Channels;

        /// <inheritdoc/>
        public bool CopyPixels(PdfImagePixelLayout layout, Span<byte> pixels, int rowBytes)
        {
            if (!readable)
            {
                return false;
            }

            pixels.Fill(gray);
            if (layout.Format == PdfImagePixelFormat.Bgra8888)
            {
                pixels[^1] = byte.MaxValue;
            }

            return rowBytes == pixels.Length;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
