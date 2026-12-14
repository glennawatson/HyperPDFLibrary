// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inline images whose computed size is not followed by <c>EI</c>, and names longer than the limit.</summary>
public sealed class ContentReaderBoundaryFuzzTests
{
    /// <summary>What follows the computed data when it is not a usable end marker: nothing, other text, a longer word or binary bytes.</summary>
    private static readonly string[] Trailers = [" \n ", " XX EI Q", " EIx EI Q", " EI \u0001 EI Q"];

    /// <summary>A computed size is trusted only when a marker followed by text comes right after it; otherwise the marker is searched for.</summary>
    [Test]
    public void AComputedSizeWithoutAMarkerFallsBackToTheSearch() =>
        Gen.Select(Gen.Byte[(byte)'a', (byte)'z'], Gen.Int[0, Trailers.Length - 1]).Sample(static (value, _) =>
        {
            byte[] pixels = [value, value, value, value];
            foreach (var trailer in Trailers)
            {
                byte[] page = [.. "BI /W 4 /H 1 /CS /G /BPC 8 ID "u8, .. pixels, .. Encoding.ASCII.GetBytes(trailer)];
                var reader = new ContentReader(page, new(), new ContentOperand[ContentReader.OperandSlots]);
                if (!reader.Next(out var image) || image != ContentOperator.BeginInlineImage
                    || !reader.Content[reader.InlineImageData].StartsWith(pixels))
                {
                    return false;
                }

                var rest = reader.Content[reader.InlineImageData][pixels.Length..];
                if (trailer.Contains('Q') && (rest.IsEmpty || !reader.Next(out var op) || op != ContentOperator.Restore))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A name longer than the limit is cut to it, escaped or not.</summary>
    [Test]
    public void OverlongNamesAreCutToTheLimit() =>
        Gen.Int[1, PdfLimits.MaxNameLength].Sample(static extra =>
        {
            var name = new string('n', PdfLimits.MaxNameLength + extra);
            var names = new PdfNameTable();
            var reader = new ContentReader(Encoding.ASCII.GetBytes($"/{name} gs /{name}#41 gs"), names, new ContentOperand[ContentReader.OperandSlots]);
            if (!reader.Next(out _))
            {
                return false;
            }

            var plain = reader.Operand(0).Name;
            if (!reader.Next(out _))
            {
                return false;
            }

            var escaped = reader.Operand(0).Name;
            return names.GetSpelling(plain).Length == PdfLimits.MaxNameLength && plain == escaped;
        });
}
