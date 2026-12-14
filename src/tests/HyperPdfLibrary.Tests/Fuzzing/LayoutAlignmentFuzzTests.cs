// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks paragraph alignment under translation and changes in the ragged edges.</summary>
public sealed class LayoutAlignmentFuzzTests
{
    /// <summary>The distance between aligned and ragged edges.</summary>
    private const int Gap = 8;

    /// <summary>The width of the column in points.</summary>
    private const int Width = 64;

    /// <summary>Single lines are centred or right aligned only when they leave enough space in the column.</summary>
    [Test]
    public void SingleLineUsesBothColumnMargins() =>
        Gen.Short.Sample(static x =>
        {
            var column = new PdfViewerRect(x, 0, x + Width, Gap);
            var right = x + Width;
            return LayoutAlignment.Detect([], column, 1) == PdfTextAlignment.Start
                && Detect(column, Line(x, right - 1)) == PdfTextAlignment.Start
                && Detect(column, Line(x + Gap, right)) == PdfTextAlignment.End
                && Detect(column, Line(x + Gap, right - Gap)) == PdfTextAlignment.Center
                && Detect(column, Line(x, right - Gap)) == PdfTextAlignment.Start
                && Detect(column, Line(x + Gap, right - 1)) == PdfTextAlignment.Start;
        });

    /// <summary>Ragged left, ragged right, centred and justified paragraphs preserve their alignment at every page position.</summary>
    [Test]
    public void SeveralLinesUseTheirSharedEdges() =>
        Gen.Short.Sample(static x =>
        {
            var right = x + Width;
            var column = new PdfViewerRect(x, 0, right, Gap);
            var full = Line(x, right);
            var left = Line(x, right - Gap);
            var end = Line(x + Gap, right);
            return Detect(column, full, left) == PdfTextAlignment.Start && Detect(column, full, end) == PdfTextAlignment.End
                && Detect(column, full, Line(x + Gap, right - Gap)) == PdfTextAlignment.Center
                && Detect(column, end, full, left) == PdfTextAlignment.Justify && Detect(column, full, left, end) == PdfTextAlignment.Start
                && Detect(column, full, Line(x + 1, right)) == PdfTextAlignment.Start;
        });

    /// <summary>Creates one line with the given horizontal edges.</summary>
    /// <param name="left">The line's start.</param>
    /// <param name="right">The line's end.</param>
    /// <returns>The line.</returns>
    private static LayoutLine Line(float left, float right) => new(0, 1, new(left, 0, right, 1));

    /// <summary>Reads the alignment at a one-point text height.</summary>
    /// <param name="column">The column bounds.</param>
    /// <param name="lines">The paragraph's lines.</param>
    /// <returns>The inferred alignment.</returns>
    private static PdfTextAlignment Detect(PdfViewerRect column, params ReadOnlySpan<LayoutLine> lines) => LayoutAlignment.Detect(lines, column, 1);
}
