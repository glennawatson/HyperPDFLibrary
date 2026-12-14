// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both directions of the annotation subtype mapping and each format's case rules.</summary>
public sealed class XfdfNamesFuzzTests
{
    /// <summary>PDF names are exact; the XML reader accepts names written in mixed case.</summary>
    [Test]
    public void CanonicalNamesRoundTrip() =>
        Gen.UInt.Sample(static mask =>
        {
            string[] subtypes = ["Text", "Highlight", "Underline", "StrikeOut", "Squiggly", "Ink", "Square", "Circle", "Line", "Polygon", "PolyLine", "FreeText", "Stamp", "Caret", "FileAttachment"];
            foreach (var subtype in subtypes)
            {
                var lowercase = subtype.ToLowerInvariant();
                var mixed = string.Concat(lowercase.Select((c, i) => (mask & (1U << i)) == 0 ? c : char.ToUpperInvariant(c)));
                if (!XfdfNames.TryGetElement(subtype, out var element) || element != lowercase || !XfdfNames.TryGetSubtype(mixed, out var result) || result != subtype
                    || XfdfNames.TryGetElement(lowercase, out _))
                {
                    return false;
                }
            }

            return !XfdfNames.TryGetElement(null, out var empty) && empty.Length == 0 && !XfdfNames.TryGetSubtype(null, out empty) && empty.Length == 0
                && !XfdfNames.TryGetSubtype($"Unknown{mask}", out _);
        });
}
