// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks parsing and ordering of PDF header and catalog version numbers.</summary>
public sealed class PdfVersionFuzzTests
{
    /// <summary>The number of decimal digits.</summary>
    private const int Radix = 10;

    /// <summary>Versions order first by major, then by minor, across the typed, boxed and operator forms.</summary>
    [Test]
    public void ComparisonsUseBothDigits() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (first, second) =>
        {
            var a = first % (Radix * Radix);
            var b = second % (Radix * Radix);
            var left = new PdfVersion(a / Radix, a % Radix);
            var right = new PdfVersion(b / Radix, b % Radix);
            var text = $"{left.Major}.{left.Minor}";
            IComparable boxed = left;
            return (left < right) == (a < b) && (left <= right) == (a <= b) && (left > right) == (a > b) && (left >= right) == (a >= b)
                && PdfVersion.Max(left, right) == (a < b ? right : left) && Math.Sign(boxed.CompareTo(right)) == Math.Sign(a.CompareTo(b)) && boxed.CompareTo(null) > 0
                && left.IsUnset == (a == 0) && left.ToString() == (a == 0 ? string.Empty : text) && PdfVersion.ParseOrUnset(text) == left
                && Array.TrueForAll(["1", "10.0", "1-0", "x.0", "1.x"], static input => !PdfVersion.TryParse(input, out var result) && result.IsUnset && PdfVersion.ParseOrUnset(input).IsUnset)
                && PdfVersion.Pdf14 < PdfVersion.Pdf15 && PdfVersion.Pdf15 < PdfVersion.Pdf17 && PdfVersion.Pdf17 < PdfVersion.Pdf20;
        });
}
