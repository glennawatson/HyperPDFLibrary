// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Reads the <c>d</c> attribute of an SVG path into moves, lines, cubic curves and closes in absolute coordinates: quadratic
/// curves become cubic ones and elliptical arcs become runs of cubic curves.
/// </summary>
internal static class SvgPathData
{
    /// <summary>Two thirds, for turning a quadratic curve into a cubic one.</summary>
    private const float TwoThirds = 2F / 3F;

    /// <summary>A quarter turn in radians, the most one cubic curve of an arc covers.</summary>
    private const float QuarterTurn = MathF.PI / 2F;

    /// <summary>Four thirds, for the length of an arc's control arms.</summary>
    private const float FourThirds = 4F / 3F;

    /// <summary>A length so small that a radius of it is no radius.</summary>
    private const float Tiny = 1e-6F;

    /// <summary>Two, for reflecting a control point through the current point.</summary>
    private const float Two = 2F;

    /// <summary>Four, for the quarter of an arc step a control arm's tangent is of.</summary>
    private const float Four = 4F;

    /// <summary>The degrees in a half turn.</summary>
    private const float HalfTurnDegrees = 180F;

    /// <summary>One half.</summary>
    private const float Half = 0.5F;

    /// <summary>Reads path data.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="segments">Receives the segments.</param>
    /// <param name="budget">The path commands still allowed; it goes down by one for each command read.</param>
    /// <returns><see langword="false"/> when the data has an error; the segments read before it are kept, as SVG asks.</returns>
    internal static bool Read(string data, List<SvgSegment> segments, ref int budget)
    {
        var reader = new SvgNumberReader(data);
        var state = default(PathState);
        var command = '\0';
        while (reader.SkipSeparators())
        {
            if (reader.TryReadCommand(out var next))
            {
                command = next;
            }
            else if (command is '\0' or 'Z' or 'z')
            {
                return false;
            }

            budget--;
            if (budget < 0 || !ReadCommand(ref reader, command, segments, ref state))
            {
                return false;
            }

            command = command switch
            {
                'M' => 'L',
                'm' => 'l',
                _ => command,
            };
        }

        return true;
    }

    /// <summary>Reads the numbers of one command and adds its segments.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="command">The command letter.</param>
    /// <param name="segments">Receives the segments.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadCommand(ref SvgNumberReader reader, char command, List<SvgSegment> segments, ref PathState state)
    {
        var relative = char.IsLower(command);
        var origin = relative ? state.Current : Vector2.Zero;
        return char.ToUpperInvariant(command) switch
        {
            'M' => ReadMove(ref reader, origin, segments, ref state),
            'L' => ReadLine(ref reader, origin, segments, ref state),
            'H' => ReadAxis(ref reader, relative, true, segments, ref state),
            'V' => ReadAxis(ref reader, relative, false, segments, ref state),
            'C' => ReadCubic(ref reader, origin, segments, ref state),
            'S' => ReadSmoothCubic(ref reader, origin, segments, ref state),
            'Q' => ReadQuadratic(ref reader, origin, segments, ref state),
            'T' => ReadSmoothQuadratic(ref reader, origin, segments, ref state),
            'A' => ReadArc(ref reader, origin, segments, ref state),
            'Z' => Close(segments, ref state),
            _ => false,
        };
    }

    /// <summary>Reads a move.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadMove(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var point))
        {
            return false;
        }

        point += origin;
        segments.Add(new(SvgSegmentKind.Move, default, default, point));
        state = new() { Current = point, Start = point, LastControl = point };
        return true;
    }

    /// <summary>Reads a line.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadLine(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var point))
        {
            return false;
        }

        AddLine(segments, ref state, point + origin);
        return true;
    }

    /// <summary>Reads a horizontal or vertical line.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="relative">Whether the number is relative to the pen.</param>
    /// <param name="horizontal">Whether the line is horizontal.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the number is not there.</returns>
    private static bool ReadAxis(ref SvgNumberReader reader, bool relative, bool horizontal, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadNumber(out var value))
        {
            return false;
        }

        var current = state.Current;
        var point = horizontal ? current with { X = relative ? current.X + value : value } : current with { Y = relative ? current.Y + value : value };
        AddLine(segments, ref state, point);
        return true;
    }

    /// <summary>Adds a line and moves the pen.</summary>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <param name="point">The end of the line.</param>
    private static void AddLine(List<SvgSegment> segments, ref PathState state, Vector2 point)
    {
        segments.Add(new(SvgSegmentKind.Line, default, default, point));
        state.Current = point;
        state.LastControl = point;
        state.LastQuadratic = point;
    }

    /// <summary>Reads a cubic curve.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadCubic(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var first) || !reader.TryReadPoint(out var second) || !reader.TryReadPoint(out var end))
        {
            return false;
        }

        AddCubic(segments, ref state, first + origin, second + origin, end + origin);
        return true;
    }

    /// <summary>Reads a cubic curve whose first control point mirrors the last curve's.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadSmoothCubic(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var second) || !reader.TryReadPoint(out var end))
        {
            return false;
        }

        AddCubic(segments, ref state, (Two * state.Current) - state.LastControl, second + origin, end + origin);
        return true;
    }

    /// <summary>Adds a cubic curve and moves the pen.</summary>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <param name="first">The first control point.</param>
    /// <param name="second">The second control point.</param>
    /// <param name="end">The end point.</param>
    private static void AddCubic(List<SvgSegment> segments, ref PathState state, Vector2 first, Vector2 second, Vector2 end)
    {
        segments.Add(new(SvgSegmentKind.Cubic, first, second, end));
        state.Current = end;
        state.LastControl = second;
        state.LastQuadratic = end;
    }

    /// <summary>Reads a quadratic curve.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadQuadratic(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var control) || !reader.TryReadPoint(out var end))
        {
            return false;
        }

        AddQuadratic(segments, ref state, control + origin, end + origin);
        return true;
    }

    /// <summary>Reads a quadratic curve whose control point mirrors the last curve's.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the numbers are relative to.</param>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadSmoothQuadratic(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadPoint(out var end))
        {
            return false;
        }

        AddQuadratic(segments, ref state, (Two * state.Current) - state.LastQuadratic, end + origin);
        return true;
    }

    /// <summary>Adds a quadratic curve as the cubic curve that draws it, and moves the pen.</summary>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <param name="control">The control point.</param>
    /// <param name="end">The end point.</param>
    private static void AddQuadratic(List<SvgSegment> segments, ref PathState state, Vector2 control, Vector2 end)
    {
        var start = state.Current;
        segments.Add(new(SvgSegmentKind.Cubic, start + (TwoThirds * (control - start)), end + (TwoThirds * (control - end)), end));
        state.Current = end;
        state.LastControl = end;
        state.LastQuadratic = control;
    }

    /// <summary>Closes the subpath and moves the pen back to its start.</summary>
    /// <param name="segments">Receives the segment.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool Close(List<SvgSegment> segments, ref PathState state)
    {
        segments.Add(new(SvgSegmentKind.Close, default, default, state.Start));
        state.Current = state.Start;
        state.LastControl = state.Start;
        state.LastQuadratic = state.Start;
        return true;
    }

    /// <summary>Reads an elliptical arc and adds it as cubic curves.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="origin">What the end point is relative to.</param>
    /// <param name="segments">Receives the segments.</param>
    /// <param name="state">Where the pen is.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    private static bool ReadArc(ref SvgNumberReader reader, Vector2 origin, List<SvgSegment> segments, ref PathState state)
    {
        if (!reader.TryReadNumber(out var rx) || !reader.TryReadNumber(out var ry) || !reader.TryReadNumber(out var rotation)
            || !reader.TryReadFlag(out var large) || !reader.TryReadFlag(out var sweep) || !reader.TryReadPoint(out var end))
        {
            return false;
        }

        end += origin;
        var radii = new Vector2(MathF.Abs(rx), MathF.Abs(ry));
        if (radii.X < Tiny || radii.Y < Tiny || Vector2.DistanceSquared(state.Current, end) < Tiny)
        {
            AddLine(segments, ref state, end);
            return true;
        }

        AddArc(segments, ref state, new(radii, rotation * MathF.PI / HalfTurnDegrees, large, sweep), end);
        return true;
    }

    /// <summary>Adds an arc, given in SVG's endpoint form, as cubic curves of at most a quarter turn each.</summary>
    /// <param name="segments">Receives the segments.</param>
    /// <param name="state">Where the pen is.</param>
    /// <param name="arc">The arc's radii, rotation and flags.</param>
    /// <param name="end">The end point.</param>
    private static void AddArc(List<SvgSegment> segments, ref PathState state, in ArcShape arc, Vector2 end)
    {
        var center = FindCenter(state.Current, end, arc, out var radii, out var start, out var sweepAngle);
        var count = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(sweepAngle) / QuarterTurn));
        var step = sweepAngle / count;
        var arm = FourThirds * MathF.Tan(step / Four);
        var rotate = Matrix3x2.CreateRotation(arc.Rotation);
        for (var i = 0; i < count; i++)
        {
            var a0 = start + (i * step);
            var a1 = a0 + step;
            var p0 = new Vector2(MathF.Cos(a0), MathF.Sin(a0));
            var p1 = new Vector2(MathF.Cos(a1), MathF.Sin(a1));
            var c1 = p0 + (arm * new Vector2(-p0.Y, p0.X));
            var c2 = p1 - (arm * new Vector2(-p1.Y, p1.X));
            var point = i == count - 1 ? end : Map(p1, radii, rotate, center);
            AddCubic(segments, ref state, Map(c1, radii, rotate, center), Map(c2, radii, rotate, center), point);
        }
    }

    /// <summary>Maps a point of the unit circle onto the arc's ellipse.</summary>
    /// <param name="unit">The point.</param>
    /// <param name="radii">The ellipse's radii.</param>
    /// <param name="rotate">The ellipse's rotation.</param>
    /// <param name="center">The ellipse's centre.</param>
    /// <returns>The point on the ellipse.</returns>
    private static Vector2 Map(Vector2 unit, Vector2 radii, Matrix3x2 rotate, Vector2 center) => Vector2.Transform(unit * radii, rotate) + center;

    /// <summary>Finds an arc's centre and angles from its end points (SVG 1.1 appendix F.6.5), growing radii too small to reach.</summary>
    /// <param name="from">The start point.</param>
    /// <param name="to">The end point.</param>
    /// <param name="arc">The arc's radii, rotation and flags.</param>
    /// <param name="radii">The radii used.</param>
    /// <param name="start">The angle of the start point.</param>
    /// <param name="sweep">The angle the arc turns through, negative for anticlockwise in SVG's y-down space.</param>
    /// <returns>The centre.</returns>
    private static Vector2 FindCenter(Vector2 from, Vector2 to, in ArcShape arc, out Vector2 radii, out float start, out float sweep)
    {
        var cos = MathF.Cos(arc.Rotation);
        var sin = MathF.Sin(arc.Rotation);
        var half = (from - to) * Half;
        var prime = new Vector2((cos * half.X) + (sin * half.Y), (-sin * half.X) + (cos * half.Y));
        radii = arc.Radii;
        var lambda = ((prime.X * prime.X) / (radii.X * radii.X)) + ((prime.Y * prime.Y) / (radii.Y * radii.Y));
        radii = lambda > 1F ? radii * MathF.Sqrt(lambda) : radii;
        var rx2 = radii.X * radii.X;
        var ry2 = radii.Y * radii.Y;
        var numerator = MathF.Max(0F, (rx2 * ry2) - (rx2 * prime.Y * prime.Y) - (ry2 * prime.X * prime.X));
        var denominator = (rx2 * prime.Y * prime.Y) + (ry2 * prime.X * prime.X);
        var factor = (arc.Large == arc.Sweep ? -1F : 1F) * MathF.Sqrt(denominator < Tiny ? 0F : numerator / denominator);
        var centerPrime = new Vector2(factor * radii.X * prime.Y / radii.Y, -factor * radii.Y * prime.X / radii.X);
        var center = new Vector2((cos * centerPrime.X) - (sin * centerPrime.Y), (sin * centerPrime.X) + (cos * centerPrime.Y)) + ((from + to) * Half);
        var u = (prime - centerPrime) / radii;
        var v = (-prime - centerPrime) / radii;
        start = MathF.Atan2(u.Y, u.X);
        sweep = MathF.Atan2((u.X * v.Y) - (u.Y * v.X), Vector2.Dot(u, v));
        sweep = arc.Sweep switch
        {
            false when sweep > 0F => sweep - MathF.Tau,
            true when sweep < 0F => sweep + MathF.Tau,
            _ => sweep,
        };
        return center;
    }

    /// <summary>An arc's radii, rotation and flags.</summary>
    /// <param name="Radii">The radii.</param>
    /// <param name="Rotation">The rotation of the x axis in radians.</param>
    /// <param name="Large">Whether the arc is the larger of the two that join the points.</param>
    /// <param name="Sweep">Whether the arc turns the positive way.</param>
    private readonly record struct ArcShape(Vector2 Radii, float Rotation, bool Large, bool Sweep);

    /// <summary>Where the pen is while a path is read.</summary>
    private struct PathState
    {
        /// <summary>Gets or sets the current point.</summary>
        internal Vector2 Current { get; set; }

        /// <summary>Gets or sets the start of the current subpath.</summary>
        internal Vector2 Start { get; set; }

        /// <summary>Gets or sets the last cubic curve's second control point, for a smooth curve after it.</summary>
        internal Vector2 LastControl { get; set; }

        /// <summary>Gets or sets the last quadratic curve's control point, for a smooth curve after it.</summary>
        internal Vector2 LastQuadratic { get; set; }
    }
}
