// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that only margin text can become a pagination artifact.</summary>
public sealed class LayoutPaginationFuzzTests
{
    /// <summary>The height of a page with known geometry.</summary>
    private const int Height = 100;

    /// <summary>Numeric runs, including multi-digit page numbers, compare the same. No text is lost when the page height is unknown.</summary>
    [Test]
    public void PageNumbersAreRemovedOnlyFromKnownMargins() =>
        Gen.Select(Gen.UShort, Gen.OneOf(0, Height / LayoutGeometry.Halves, Height - 1), Gen.Bool, Gen.Enum<LayoutLineKind>()).Sample(static (number, y, known, kind) =>
        {
            var text = number.ToString(CultureInfo.InvariantCulture);
            var bounds = new PdfViewerRect(0, y, 1, y + 1);
            LayoutItem[] items = [new(bounds, 0, 0, text.Length)];
            LayoutLine[] lines = [new(0, 1, bounds, kind, 0)];
            List<PaginationLine> found = [];
            var count = lines.Length;
            LayoutPagination.Extract(text, items, lines, ref count, known ? Height : 0, null, found);
            var removed = known && kind == LayoutLineKind.Text && y != Height / LayoutGeometry.Halves;
            return count == (removed ? 0 : 1) && found.Count == (removed ? 1 : 0) && found.TrueForAll(static line => line.Kind == PdfPaginationKind.PageNumber);
        });

    /// <summary>Comparison trims whitespace and normalizes digit runs without joining runs on opposite sides of a space.</summary>
    [Test]
    public void KeysNormalizeCaseDigitsAndWhitespace() =>
        Gen.Select(Gen.UShort, Gen.OneOf(string.Empty, " ", "\t\n"), Gen.Bool).Sample(static (number, white, empty) =>
        {
            var digits = number.ToString(CultureInfo.InvariantCulture);
            var text = empty ? white : $"{white}{digits} SECTION\t  {digits}{white}";
            var buffer = new char[text.Length];
            var length = LayoutPagination.Compare(text, buffer);
            return buffer.AsSpan(0, length).SequenceEqual(empty ? string.Empty : "# section #");
        });
}
