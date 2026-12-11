// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>
/// Serves the rows of 8-bit samples stored as one plane per component, as a DCTDecode reader writes them, by interleaving
/// each row's components as it is asked for.
/// </summary>
internal readonly ref struct PlanarImageRows : IImageRows
{
    /// <summary>The planes, one after another, each <c>width * height</c> bytes.</summary>
    private readonly ReadOnlySpan<byte> _planes;

    /// <summary>The samples in a row of one plane.</summary>
    private readonly int _width;

    /// <summary>The bytes in one plane.</summary>
    private readonly int _planeBytes;

    /// <summary>The number of planes.</summary>
    private readonly int _components;

    /// <summary>Initializes a new instance of the <see cref="PlanarImageRows"/> struct.</summary>
    /// <param name="planes">The planes, one after another.</param>
    /// <param name="width">The width in samples.</param>
    /// <param name="height">The height in rows.</param>
    /// <param name="components">The number of planes.</param>
    internal PlanarImageRows(ReadOnlySpan<byte> planes, int width, int height, int components)
    {
        _planes = planes;
        _width = width;
        _planeBytes = width * height;
        _components = components;
    }

    /// <inheritdoc/>
    public bool UsesBuffer => _components > 1;

    /// <inheritdoc/>
    public ReadOnlySpan<byte> GetRow(int y, Span<byte> buffer)
    {
        var start = y * _width;
        if (_components == 1)
        {
            return _planes.Slice(start, _width);
        }

        var row = buffer[..(_width * _components)];
        for (var component = 0; component < _components; component++)
        {
            var plane = _planes.Slice((component * _planeBytes) + start, _width);
            for (int x = 0, i = component; x < plane.Length; x++, i += _components)
            {
                row[i] = plane[x];
            }
        }

        return row;
    }
}
