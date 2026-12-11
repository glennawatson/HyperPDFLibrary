// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Optimizing;

/// <summary>Builds deterministic 1-bit test pages in the PDF layout: packed rows, most significant bit first, 0 for black.</summary>
internal static class BilevelTestPages
{
    /// <summary>The columns of every test glyph.</summary>
    private const int GlyphColumns = 5;

    /// <summary>The rows of every test glyph.</summary>
    private const int GlyphRows = 7;

    /// <summary>The share of glyphs drawn one glyph pixel lower, as on a descending line.</summary>
    private const int DropOneIn = 3;

    /// <summary>The bits in a byte, as a shift.</summary>
    private const int ByteShift = 3;

    /// <summary>The mask of a pixel's bit within its byte.</summary>
    private const int BitMask = 7;

    /// <summary>The bit of the first pixel in a byte.</summary>
    private const int FirstBit = 0x80;

    /// <summary>The gap, in glyph pixels, between glyphs on a line.</summary>
    private const int GlyphGap = 2;

    /// <summary>The gap, in glyph pixels, between lines.</summary>
    private const int LineGap = 4;

    /// <summary>The glyph pixel rows of the test glyphs, five columns wide.</summary>
    private static readonly string[][] Glyphs =
    [
        [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ["####.", "#...#", "####.", "#...#", "#...#", "#...#", "####."],
        [".####", "#....", "#....", "#....", "#....", "#....", ".####"],
        ["####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####."],
        ["#####", "#....", "####.", "#....", "#....", "#....", "#####"],
        ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
    ];

    /// <summary>Gets the bytes of one packed row.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The row bytes.</returns>
    internal static int RowBytes(int width) => (width + BitMask) >> ByteShift;

    /// <summary>Creates a page of text-like lines: the test glyphs at scale, with a little vertical jitter.</summary>
    /// <param name="page">The page size.</param>
    /// <param name="style">The scale, seed and stray pixels.</param>
    /// <returns>The rows.</returns>
    internal static byte[] Text(ImageSize page, BilevelTextStyle style)
    {
        var (width, height) = page;
        var scale = style.Scale;
        var rows = new byte[RowBytes(width) * height];
        rows.AsSpan().Fill(byte.MaxValue);
        var random = new SeededRandom(style.Seed);
        var glyphWidth = GlyphColumns * scale;
        var glyphHeight = GlyphRows * scale;
        var pitch = glyphWidth + (GlyphGap * scale);
        for (var top = scale; top + glyphHeight + (GlyphGap * scale) < height; top += glyphHeight + (LineGap * scale))
        {
            for (var left = scale; left + glyphWidth < width; left += pitch)
            {
                var glyph = Glyphs[random.Next(Glyphs.Length)];
                var drop = random.Next(DropOneIn) == 0 ? scale : 0;
                Draw(rows, page, glyph, left, top + drop, scale);
            }
        }

        for (var i = 0; i < style.StrayPixels; i++)
        {
            SetBlack(rows, width, random.Next(width), random.Next(height));
        }

        return rows;
    }

    /// <summary>Flips a pixel.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="width">The page width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    internal static void Flip(byte[] rows, int width, int x, int y) =>
        rows[(y * RowBytes(width)) + (x >> ByteShift)] ^= (byte)(FirstBit >> (x & BitMask));

    /// <summary>Sets a pixel black.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="width">The width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    private static void SetBlack(byte[] rows, int width, int x, int y) =>
        rows[(y * RowBytes(width)) + (x >> ByteShift)] &= (byte)~(FirstBit >> (x & BitMask));

    /// <summary>Draws a scaled glyph, clipped to the page.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="page">The page size.</param>
    /// <param name="glyph">The glyph rows.</param>
    /// <param name="left">The glyph's left edge.</param>
    /// <param name="top">The glyph's top edge.</param>
    /// <param name="scale">The pixels per glyph pixel.</param>
    private static void Draw(byte[] rows, ImageSize page, string[] glyph, int left, int top, int scale)
    {
        for (var gy = 0; gy < glyph.Length; gy++)
        {
            for (var gx = 0; gx < glyph[gy].Length; gx++)
            {
                if (glyph[gy][gx] != '#')
                {
                    continue;
                }

                for (var y = top + (gy * scale); y < Math.Min(top + ((gy + 1) * scale), page.Height); y++)
                {
                    for (var x = left + (gx * scale); x < Math.Min(left + ((gx + 1) * scale), page.Width); x++)
                    {
                        SetBlack(rows, page.Width, x, y);
                    }
                }
            }
        }
    }
}
