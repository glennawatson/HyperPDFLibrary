// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Unicode private use characters in every human-readable tag string.</summary>
public sealed class WtpdfTextScanFuzzTests
{
    /// <summary>Characters at both ends of each private use area are reported. Adjacent code points are not.</summary>
    /// <param name="start">The first code point in an area.</param>
    /// <param name="end">The last code point in that area.</param>
    [Test]
    [Arguments(0xE000, 0xF8FF)]
    [Arguments(0xF0000, 0xFFFFD)]
    [Arguments(0x100000, 0x10FFFD)]
    public void AllTagTextObeysTheSameUnicodeRanges(int start, int end) =>
        Gen.Select(Gen.OneOf(start - 1, start, end, end + 1), Gen.Byte).Sample((point, id) =>
        {
            // U+DFFF is an unpaired surrogate, which a text reader replaces, not a private use character.
            var character = point <= char.MaxValue ? ((char)point).ToString() : char.ConvertFromUtf32(point);
            var text = $"label{character}";
            var elements = new PdfStructureElement[]
            {
                new(new(null), new(id + 1, 0), null) { AlternateText = text },
                new(new(null), new(id + 1, 0), null) { ActualText = text },
                new(new(null), new(id + 1, 0), null) { Expansion = text },
                new(new(null), new(id + 1, 0), null) { Title = text },
            };
            List<PdfWtpdfFinding> findings = [];
            foreach (var element in elements)
            {
                WtpdfTextScan.Check(element, findings);
            }

            return findings.Count == (point >= start && point <= end ? elements.Length : 0) && findings.TrueForAll(f => f.Clause == "8.6" && f.ElementNumber == id + 1);
        });
}
