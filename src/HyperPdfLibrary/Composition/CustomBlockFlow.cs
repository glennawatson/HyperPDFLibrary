// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>A custom component placed in the flow: measured and drawn once, then placed whole or split at its break points.</summary>
[DebuggerDisplay("CustomBlockFlow: {_consumed}")]
internal sealed class CustomBlockFlow : Flowable
{
    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>Distances closer than this are the same, so rounding does not leave a sliver of a component for the next page.</summary>
    private const float Tolerance = 0.001F;

    /// <summary>How much wider than its column a component may be before it is reported.</summary>
    private const float WidthTolerance = 0.01F;

    /// <summary>The document and its styles.</summary>
    private readonly LayoutEnv _env;

    /// <summary>The block.</summary>
    private readonly PdfCustomBlock _block;

    /// <summary>Where the block is.</summary>
    private readonly FlattenScope _scope;

    /// <summary>The component measured and drawn, once the room it has is known.</summary>
    private ComponentDrawing? _drawing;

    /// <summary>The component's structure node, once it is drawn with alternative text.</summary>
    private StructNode? _node;

    /// <summary>How far down from its top the component is placed so far.</summary>
    private float _consumed;

    /// <summary>Initializes a new instance of the <see cref="CustomBlockFlow"/> class.</summary>
    /// <param name="env">The document and its styles.</param>
    /// <param name="block">The block.</param>
    /// <param name="scope">Where the block is.</param>
    internal CustomBlockFlow(LayoutEnv env, PdfCustomBlock block, FlattenScope scope)
    {
        _env = env;
        _block = block;
        _scope = scope;
    }

    /// <inheritdoc/>
    internal override float SpaceBefore => _block.SpaceBefore;

    /// <inheritdoc/>
    internal override float SpaceAfter => _block.SpaceAfter;

    /// <inheritdoc/>
    internal override StructNode? Node => _node;

    /// <summary>
    /// Determines whether a command goes with a piece of a split component: drawing above the component goes with the first piece,
    /// drawing below it with the last, and a command with no place with the first.
    /// </summary>
    /// <param name="anchor">The y the command belongs to, from the component's bottom; <see cref="float.NaN"/> for none.</param>
    /// <param name="top">The y of the top of the piece.</param>
    /// <param name="bottom">The y of the bottom of the piece.</param>
    /// <param name="first">Whether the piece is the first.</param>
    /// <param name="last">Whether the piece is the last.</param>
    /// <returns><see langword="true"/> when the command is drawn with the piece.</returns>
    internal static bool IsInPiece(float anchor, float top, float bottom, bool first, bool last) =>
        float.IsNaN(anchor) ? first : (first || anchor <= top + Tolerance) && (last || anchor > bottom);

    /// <inheritdoc/>
    internal override float MeasureStart(FlowCursor cursor) => Ensure(cursor).NextBreak(_consumed) - _consumed;

    /// <inheritdoc/>
    internal override PlaceResult Place(FlowCursor cursor)
    {
        var drawing = Ensure(cursor);
        if (_consumed >= drawing.Height)
        {
            return PlaceResult.Finished;
        }

        var end = ChooseEnd(drawing, cursor);
        if (end <= _consumed)
        {
            return PlaceResult.NeedsPage;
        }

        Draw(drawing, cursor, end);
        cursor.Y -= end - _consumed;
        _consumed = end;
        return _consumed >= drawing.Height - Tolerance ? PlaceResult.Finished : PlaceResult.NeedsPage;
    }

    /// <summary>Measures and draws the component the first time it is needed.</summary>
    /// <param name="cursor">The cursor, for the room it has.</param>
    /// <returns>The drawing.</returns>
    private ComponentDrawing Ensure(FlowCursor cursor) => _drawing ??= Lay(cursor);

    /// <summary>Measures and draws the component.</summary>
    /// <param name="cursor">The cursor, for the room it has.</param>
    /// <returns>The drawing; empty when the component threw or gave a size that is not one.</returns>
    private ComponentDrawing Lay(FlowCursor cursor)
    {
        var available = MathF.Max(1F, cursor.Width - _scope.Indent);
        var columnHeight = cursor.Top - cursor.BottomBase;
        PdfComponentSize size;
        try
        {
            size = _block.Component.Measure(new(available, columnHeight, _env.Styles));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Fail("measured", exception);
        }

        if (!float.IsFinite(size.Width) || !float.IsFinite(size.Height) || size.Width < 0F || size.Height < 0F)
        {
            var message = $"A component measured itself as {size.Width} by {size.Height} points, which is not a size; it was dropped from the layout.";
            _env.Report(PdfComposeIssue.InvalidGeometry, PdfComposeSeverity.Error, message, _block.Id, 0);
            return ComponentDrawing.Empty;
        }

        if (size.Width > available + WidthTolerance)
        {
            var message = $"A component is {size.Width} points wide in a column {available} points wide, so it is drawn past the column's edge.";
            _env.Report(PdfComposeIssue.OversizedContent, PdfComposeSeverity.Warning, message, _block.Id, 0);
        }

        var breaks = GetBreaks(size, columnHeight);
        var node = _block.AlternativeText is { } text ? _env.CreateNode(_block.StructureType, _scope.Parent, PdfTagOptions.Default with { AlternativeText = text }) : null;
        _node = node;
        var canvas = new PdfComponentCanvas(size.Width, size.Height, _env.Styles, node, cursor.Artifact);
        try
        {
            _block.Component.Draw(canvas);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Fail("drawn", exception);
        }

        return new(size.Width, size.Height, canvas.Commands, breaks);
    }

    /// <summary>Keeps the break points that are inside the component, in order, ending with its height.</summary>
    /// <param name="size">The component's size and break points.</param>
    /// <param name="columnHeight">The height of a whole column.</param>
    /// <returns>The break points.</returns>
    private List<float> GetBreaks(PdfComponentSize size, float columnHeight)
    {
        var breaks = new List<float>(size.BreakPoints.Count + 1);
        foreach (var point in size.BreakPoints)
        {
            if (float.IsFinite(point) && point > 0F && point < size.Height && (breaks.Count == 0 || point > breaks[^1]))
            {
                breaks.Add(point);
            }
        }

        breaks.Add(size.Height);
        var last = 0F;
        foreach (var point in breaks)
        {
            if (point - last > columnHeight + WidthTolerance)
            {
                const string Message = "A piece of a component is taller than a whole page, so it is drawn past the foot of the page.";
                _env.Report(PdfComposeIssue.OversizedContent, PdfComposeSeverity.Warning, Message, _block.Id, 0);
                break;
            }

            last = point;
        }

        return breaks;
    }

    /// <summary>Reports a component that threw.</summary>
    /// <param name="stage">What was being done.</param>
    /// <param name="exception">What it threw.</param>
    /// <returns>An empty drawing.</returns>
    private ComponentDrawing Fail(string stage, Exception exception)
    {
        _env.Report(PdfComposeIssue.ComponentFailed, PdfComposeSeverity.Error, $"A component threw while it was {stage}: {exception.Message}", _block.Id, 0);
        return ComponentDrawing.Empty;
    }

    /// <summary>Chooses how far down the component this page's piece goes.</summary>
    /// <param name="drawing">The drawing.</param>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The distance from the top, or no more than <see cref="_consumed"/> when nothing fits.</returns>
    private float ChooseEnd(ComponentDrawing drawing, FlowCursor cursor)
    {
        var end = _consumed;
        foreach (var point in drawing.Breaks)
        {
            if (point > _consumed && point - _consumed <= cursor.Remaining + Tolerance)
            {
                end = point;
            }
        }

        // At the top of a column the next piece goes in even when it is too tall, so the layout always moves on.
        return end <= _consumed && cursor.AtTop ? drawing.NextBreak(_consumed) : end;
    }

    /// <summary>Draws the commands that belong to a piece.</summary>
    /// <param name="drawing">The drawing.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="end">The distance from the top where the piece ends.</param>
    private void Draw(ComponentDrawing drawing, FlowCursor cursor, float end)
    {
        var available = cursor.Width - _scope.Indent;
        var spare = _block.Alignment switch
        {
            PdfTextAlignment.Center => (available - drawing.Width) * Half,
            PdfTextAlignment.Right => available - drawing.Width,
            _ => 0F,
        };
        var x = cursor.Left + _scope.Indent + MathF.Max(0F, spare);
        var top = drawing.Height - _consumed;
        var bottom = drawing.Height - end;
        var dy = cursor.Y - top;
        var first = _consumed <= 0F;

        // The last piece is the one that reaches the bottom of the component.
        var last = end >= drawing.Height - Tolerance;
        foreach (var command in drawing.Commands)
        {
            if (IsInPiece(command.AnchorY, top, bottom, first, last))
            {
                cursor.Page.Commands.Add(command.Offset(x, dy));
            }
        }
    }

    /// <summary>A component measured and drawn.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Commands">What it drew, from its bottom left corner.</param>
    /// <param name="Breaks">The distances from the top at which it may split, ending with its height.</param>
    internal sealed record ComponentDrawing(float Width, float Height, List<DrawCommand> Commands, List<float> Breaks)
    {
        /// <summary>Gets a drawing of nothing.</summary>
        internal static ComponentDrawing Empty => new(0F, 0F, [], [0F]);

        /// <summary>Gets the first break point after a distance.</summary>
        /// <param name="from">The distance from the top.</param>
        /// <returns>The break point, or the height.</returns>
        internal float NextBreak(float from)
        {
            foreach (var point in Breaks)
            {
                if (point > from + Tolerance)
                {
                    return point;
                }
            }

            return Height;
        }
    }
}
