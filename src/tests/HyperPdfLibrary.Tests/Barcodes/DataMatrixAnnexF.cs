// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Barcodes;

/// <summary>Assigns each mapping module its one-based bit number using ISO/IEC 16022 Annex F. Negative denotes fixed dark.</summary>
internal static class DataMatrixAnnexF
{
    /// <summary>The diagonal stride.</summary>
    private const int Step = 2;

    /// <summary>The displacement to the next diagonal.</summary>
    private const int Jump = 3;

    /// <summary>The initial row and the wrap correction base.</summary>
    private const int Four = 4;

    /// <summary>The number of bits per symbol character.</summary>
    private const int Eight = 8;

    /// <summary>The ordinary codeword positions relative to its last bit.</summary>
    private static readonly Cell[] Utah = [new(-2, -2), new(-2, -1), new(-1, -2), new(-1, -1), new(-1, 0), new(0, -2), new(0, -1), new(0, 0)];

    /// <summary>The four exceptional placements. Negative coordinates count from the far edge.</summary>
    private static readonly Cell[][] Corners =
    [
        [new(-1, 0), new(-1, 1), new(-1, 2), new(0, -2), new(0, -1), new(1, -1), new(2, -1), new(3, -1)],
        [new(-3, 0), new(-2, 0), new(-1, 0), new(0, -4), new(0, -3), new(0, -2), new(0, -1), new(1, -1)],
        [new(-3, 0), new(-2, 0), new(-1, 0), new(0, -2), new(0, -1), new(1, -1), new(2, -1), new(3, -1)],
        [new(-1, 0), new(-1, -1), new(0, -3), new(0, -2), new(0, -1), new(1, -3), new(1, -2), new(1, -1)],
    ];

    /// <summary>Builds the Annex F bit map for a mapping area without finder edges.</summary>
    /// <param name="height">The number of mapping rows.</param>
    /// <param name="width">The number of mapping columns.</param>
    /// <returns>The input bit number or fixed module at every position.</returns>
    internal static int[] Map(int height, int width)
    {
        var map = new int[height * width];
        var bit = 0;
        var row = Four;
        var col = 0;
        do
        {
            var corner = CornerIndex(row, col, height, width);
            if (corner >= 0)
            {
                foreach (var cell in Corners[corner])
                {
                    bit++;
                    map[(((cell.Row + height) % height) * width) + ((cell.Column + width) % width)] = bit;
                }
            }

            Diagonal(-Step, Step);
            row++;
            col += Jump;
            Diagonal(Step, -Step);
            row += Jump;
            col++;
        }
        while (row < height || col < width);

        if (map[^1] == 0)
        {
            map[^1] = -1;
            map[map.Length - width - Step] = -1;
        }

        return map;

        void Diagonal(int rowStep, int columnStep)
        {
            do
            {
                if ((uint)row < (uint)height && (uint)col < (uint)width && map[(row * width) + col] == 0)
                {
                    foreach (var offset in Utah)
                    {
                        bit++;
                        map[Wrapped(row + offset.Row, col + offset.Column, height, width)] = bit;
                    }
                }

                row += rowStep;
                col += columnStep;
            }
            while (rowStep < 0 ? row >= 0 && col < width : row < height && col >= 0);
        }
    }

    /// <summary>Identifies a special placement at the start of a pair of diagonals.</summary>
    /// <param name="row">The current row.</param>
    /// <param name="column">The current column.</param>
    /// <param name="height">The mapping rows.</param>
    /// <param name="width">The mapping columns.</param>
    /// <returns>The index into the four corner patterns, or -1 for an ordinary sweep.</returns>
    private static int CornerIndex(int row, int column, int height, int width)
    {
        if (row == height && column == 0)
        {
            return 0;
        }

        if (row == height - Step && column == 0)
        {
            if (width % Four != 0)
            {
                return 1;
            }

            return (uint)width % Eight == Four ? Step : -1;
        }

        return row == height + Four && column == Step && width % Eight == 0 ? Jump : -1;
    }

    /// <summary>Wraps a Utah module crossing the top or left edge to the opposite side.</summary>
    /// <param name="row">The unwrapped row.</param>
    /// <param name="column">The unwrapped column.</param>
    /// <param name="height">The mapping rows.</param>
    /// <param name="width">The mapping columns.</param>
    /// <returns>The row-major offset.</returns>
    private static int Wrapped(int row, int column, int height, int width)
    {
        if (row < 0)
        {
            row += height;
            column += Four - ((height + Four) % Eight);
        }

        if (column < 0)
        {
            column += width;
            row += Four - ((width + Four) % Eight);
        }

        return (row * width) + column;
    }

    /// <summary>A row and column of a symbol character.</summary>
    /// <param name="Row">The row coordinate.</param>
    /// <param name="Column">The column coordinate.</param>
    private readonly record struct Cell(int Row, int Column);
}
