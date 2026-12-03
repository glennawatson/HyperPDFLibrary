// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Composition;

/// <summary>Fills or strokes a path.</summary>
/// <param name="Node">The structure node, or <see langword="null"/> for an artifact.</param>
/// <param name="Artifact">The kind of artifact when there is no node.</param>
/// <param name="Path">The path.</param>
/// <param name="Fill">The fill colour, or <see langword="null"/> for none.</param>
/// <param name="Pen">The pen for the outline, or <see langword="null"/> for none.</param>
internal sealed record PathCommand(StructNode? Node, PdfArtifactKind Artifact, PdfComponentPath Path, PdfCanvasColor? Fill, PdfPen? Pen) : DrawCommand(Node, Artifact)
{
    /// <inheritdoc/>
    internal override float AnchorY
    {
        get
        {
            Path.GetVerticalRange(out var low, out var high);
            return Between(low, high);
        }
    }

    /// <inheritdoc/>
    internal override float Low
    {
        get
        {
            Path.GetVerticalRange(out var low, out _);
            return low;
        }
    }

    /// <inheritdoc/>
    internal override float High
    {
        get
        {
            Path.GetVerticalRange(out _, out var high);
            return high;
        }
    }

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state)
    {
        if (Path.Count == 0 || (Fill is null && Pen is null))
        {
            return;
        }

        ref var content = ref canvas.Content;
        content.SaveState();
        Fill?.ApplyFill(ref content);
        Pen?.Apply(ref content);
        WriteSegments(ref content);
        if (Fill is null)
        {
            content.Stroke();
        }
        else if (Pen is null)
        {
            content.Fill();
        }
        else
        {
            content.FillAndStroke();
        }

        content.RestoreState();
    }

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this with { Path = Path.Offset(dx, dy) };

    /// <summary>Writes the path's segments.</summary>
    /// <param name="content">The page's content.</param>
    private void WriteSegments(ref PdfContentBuilder content)
    {
        foreach (var segment in Path.Segments)
        {
            switch (segment.Kind)
            {
                case PathSegmentKind.Move:
                {
                    content.MoveTo(segment.End.X, segment.End.Y);
                    break;
                }

                case PathSegmentKind.Line:
                {
                    content.LineTo(segment.End.X, segment.End.Y);
                    break;
                }

                case PathSegmentKind.Curve:
                {
                    content.CurveTo(segment.Control1.X, segment.Control1.Y, segment.Control2.X, segment.Control2.Y, segment.End.X, segment.End.Y);
                    break;
                }

                default:
                {
                    content.ClosePath();
                    break;
                }
            }
        }
    }
}
