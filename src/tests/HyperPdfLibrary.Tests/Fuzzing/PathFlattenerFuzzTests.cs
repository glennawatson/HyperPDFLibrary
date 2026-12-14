// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the rasterizer flattens straight and undefined cubic bends.</summary>
public sealed class PathFlattenerFuzzTests
{
    /// <summary>Collinear, equally spaced controls need one edge. A non-finite bend also falls back to the finite chord.</summary>
    [Test]
    public void StraightAndUndefinedBendsKeepTheChord() => Gen.Byte.Sample(static start =>
    {
        var p0 = new Vector2(start, start);
        var p1 = p0 + Vector2.One;
        var p2 = p1 + Vector2.One;
        var p3 = p2 + Vector2.One;
        using var edges = new EdgeList();
        foreach (var control in new[] { p1, new Vector2(float.NaN) })
        {
            edges.Clear();
            PathFlattener.AddCubic(p0, control, p2, p3, edges);
            if (edges.Count != 1 || !edges.Values.SequenceEqual(new[] { p0.X, p0.Y, p3.X, p3.Y }))
            {
                return false;
            }
        }

        return true;
    });
}
