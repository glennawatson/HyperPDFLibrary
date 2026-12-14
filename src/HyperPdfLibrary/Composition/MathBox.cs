// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>A formula, or part of one, laid out: its size and what it draws, from the left of its baseline.</summary>
[DebuggerDisplay("MathBox: {Width} x {Ascent}+{Descent}")]
internal sealed class MathBox
{
    /// <summary>Gets or sets the width in points.</summary>
    internal float Width { get; set; }

    /// <summary>Gets or sets how far it rises above the baseline.</summary>
    internal float Ascent { get; set; }

    /// <summary>Gets or sets how far it falls below the baseline.</summary>
    internal float Descent { get; set; }

    /// <summary>Gets the pieces it draws.</summary>
    internal List<MathPiece> Pieces { get; } = [];

    /// <summary>Copies another box's pieces into this one, moved.</summary>
    /// <param name="other">The other box.</param>
    /// <param name="dx">The move across.</param>
    /// <param name="dy">The move up.</param>
    internal void Add(MathBox other, float dx, float dy)
    {
        foreach (var piece in other.Pieces)
        {
            Pieces.Add(piece with { X = piece.X + dx, Y = piece.Y + dy, Path = piece.Path?.Offset(dx, dy) });
        }
    }

    /// <summary>Makes the drawing commands.</summary>
    /// <param name="node">The structure node, or <see langword="null"/>.</param>
    /// <param name="artifact">The kind of artifact when there is no node.</param>
    /// <returns>The commands.</returns>
    internal List<DrawCommand> Render(StructNode? node, PdfArtifactKind artifact)
    {
        var commands = new List<DrawCommand>(Pieces.Count);
        foreach (var piece in Pieces)
        {
            if (piece.Text is { } text)
            {
                commands.Add(new TextCommand(node, artifact, Required.Value(piece.Font), piece.Size, piece.Color, piece.X, piece.Y, text));
            }
            else if (piece.Path is { } path)
            {
                commands.Add(new PathCommand(node, artifact, path, piece.Fill ? piece.Color : null, piece.Fill ? null : new PdfPen(piece.Color, piece.Size)));
            }
        }

        return commands;
    }
}
