// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Measures putting the words of a right-to-left text object in the order they were typed.</summary>
public class PdfRightToLeftTextBenchmarks
{
    /// <summary>A Hebrew line with digits in it, as a page draws it.</summary>
    private const string HebrewLine = "\u05DD\u05D5\u05DC\u05E9 \u05DD\u05D5\u05DC\u05E9 123 \u05DD\u05D5\u05DC\u05E9 \u05DD\u05D5\u05DC\u05E9";

    /// <summary>A left-to-right line, which has nothing to turn round.</summary>
    private const string LatinLine = "The quick brown fox jumps over the lazy dog 123";

    /// <summary>Turns a right-to-left line round.</summary>
    /// <returns>The line in typed order.</returns>
    [Benchmark]
    public string ToTyped_RightToLeftLine() => PdfRightToLeftText.ToTyped(HebrewLine);

    /// <summary>Passes a left-to-right line through, which is the common case.</summary>
    /// <returns>The same line.</returns>
    [Benchmark]
    public string ToTyped_LeftToRightLine() => PdfRightToLeftText.ToTyped(LatinLine);
}
