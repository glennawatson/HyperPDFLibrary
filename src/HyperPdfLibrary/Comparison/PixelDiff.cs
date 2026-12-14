// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Comparison;

/// <summary>Renders two pages and finds where their pixels differ beyond an antialiasing tolerance.</summary>
internal static class PixelDiff
{
    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The colour channels of a BGRA pixel, without alpha.</summary>
    private const int Channels = 3;

    /// <summary>Compares two pages' pixels.</summary>
    /// <param name="before">The first page's document and index.</param>
    /// <param name="after">The second page's document and index.</param>
    /// <param name="options">The options, with both renderers.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The regions that differ, in points, and how many pixels differ.</returns>
    internal static async ValueTask<(List<PdfViewerRect> Regions, int Changed)> CompareAsync(
        (PdfDocument Document, int Index) before,
        (PdfDocument Document, int Index) after,
        PdfCompareOptions options,
        CancellationToken cancellationToken)
    {
        var scale = options.Scale;
        var first = await RenderAsync(Required.Value(options.BeforeRenderer), before.Document, before.Index, scale, cancellationToken).ConfigureAwait(false);
        var second = await RenderAsync(Required.Value(options.AfterRenderer), after.Document, after.Index, scale, cancellationToken).ConfigureAwait(false);
        if (first.Width != second.Width || first.Height != second.Height)
        {
            var width = Math.Max(first.Width, second.Width) / scale;
            var height = Math.Max(first.Height, second.Height) / scale;
            return ([new(0F, 0F, width, height)], Math.Max(first.Width * first.Height, second.Width * second.Height));
        }

        return Diff(first, second, options);
    }

    /// <summary>Renders a whole page.</summary>
    /// <param name="renderer">The renderer.</param>
    /// <param name="document">The document.</param>
    /// <param name="index">The page.</param>
    /// <param name="scale">The pixels per point.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The pixels and size.</returns>
    /// <exception cref="InvalidOperationException">The page could not be rendered.</exception>
    private static async ValueTask<(byte[] Pixels, int Width, int Height)> RenderAsync(PdfPageRenderer renderer, PdfDocument document, int index, float scale, CancellationToken cancellationToken)
    {
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(document, index), 0, scale, out var width, out var height);
        var pixels = new byte[width * height * BytesPerPixel];
        if (!await renderer.RenderAsync(new(index, scale, 0, 0, 0, PdfRenderFlags.None), pixels, width, height, width * BytesPerPixel, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Page {index} could not be rendered for comparison.");
        }

        return (pixels, width, height);
    }

    /// <summary>Finds the squares of pixels that differ, joining neighbours on a row.</summary>
    /// <param name="first">The first page's pixels.</param>
    /// <param name="second">The second page's pixels.</param>
    /// <param name="options">The options.</param>
    /// <returns>The regions in points and the count of changed pixels.</returns>
    private static (List<PdfViewerRect> Regions, int Changed) Diff((byte[] Pixels, int Width, int Height) first, (byte[] Pixels, int Width, int Height) second, PdfCompareOptions options)
    {
        var tile = Math.Max(options.TileSize, 1);
        var columns = (first.Width + tile - 1) / tile;
        var rows = (first.Height + tile - 1) / tile;
        var changedTiles = new bool[rows][];
        var changed = 0;
        for (var r = 0; r < rows; r++)
        {
            changedTiles[r] = new bool[columns];
        }

        for (var y = 0; y < first.Height; y++)
        {
            var row = changedTiles[y / tile];
            for (var x = 0; x < first.Width; x++)
            {
                if (!Differs(first.Pixels, second.Pixels, ((y * first.Width) + x) * BytesPerPixel, options.ChannelTolerance))
                {
                    continue;
                }

                changed++;
                row[x / tile] = true;
            }
        }

        var regions = new List<PdfViewerRect>();
        var size = tile / options.Scale;
        for (var r = 0; r < rows; r++)
        {
            AddRuns(changedTiles[r], r, size, regions);
        }

        return (regions, changed);
    }

    /// <summary>Adds a region for each run of changed squares on a row.</summary>
    /// <param name="row">Which squares on the row changed.</param>
    /// <param name="r">The row.</param>
    /// <param name="size">The side of a square in points.</param>
    /// <param name="regions">Receives the regions.</param>
    private static void AddRuns(bool[] row, int r, float size, List<PdfViewerRect> regions)
    {
        var c = 0;
        while (c < row.Length)
        {
            if (!row[c])
            {
                c++;
                continue;
            }

            var start = c;
            while (c < row.Length && row[c])
            {
                c++;
            }

            regions.Add(new(start * size, r * size, c * size, (r + 1) * size));
        }
    }

    /// <summary>Determines whether a pixel differs in any colour channel beyond the tolerance.</summary>
    /// <param name="a">The first pixels.</param>
    /// <param name="b">The second pixels.</param>
    /// <param name="at">The pixel's first byte.</param>
    /// <param name="tolerance">The largest difference allowed.</param>
    /// <returns><see langword="true"/> when it differs.</returns>
    private static bool Differs(byte[] a, byte[] b, int at, int tolerance)
    {
        for (var c = 0; c < Channels; c++)
        {
            if (Math.Abs(a[at + c] - b[at + c]) > tolerance)
            {
                return true;
            }
        }

        return false;
    }
}
