// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation classification across levels and case changes.</summary>
public sealed class PdfAConversionAnnotationTypesFuzzTests
{
    /// <summary>Every common annotation has the same classification. The later editions add distinct sets of types.</summary>
    [Test]
    public void SubtypesAreCaseSensitiveAndEditionSpecific() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.Bool).Sample(static (level, altered) =>
        {
            var part = PdfALevels.Part(level);
            return Matches(level, "Text Link FreeText Line Square Circle Highlight Underline Squiggly StrikeOut Stamp Ink Popup Widget PrinterMark TrapNet", altered, true)
                && Matches(level, "Polygon PolyLine Caret Watermark Redact", altered, part != PdfAClaim.Part1)
                && Matches(level, "FileAttachment", altered, part is PdfAClaim.Part2 or PdfAClaim.Part3 || level == PdfALevel.PdfA4F)
                && Matches(level, "Projection", altered, part == PdfAClaim.Part4)
                && Matches(level, "3D RichMedia", altered, level == PdfALevel.PdfA4E)
                && Matches(level, "Movie Screen Sound", altered, false);
        });

    /// <summary>Compares all types in a group with the group's classification.</summary>
    /// <param name="level">The target level.</param>
    /// <param name="names">The type names separated by spaces.</param>
    /// <param name="altered">Whether to change the case.</param>
    /// <param name="allowed">Whether the group is permitted.</param>
    /// <returns>Whether every type was classified correctly.</returns>
    private static bool Matches(PdfALevel level, string names, bool altered, bool allowed) =>
        names.Split(' ').All(name => PdfAConversionAnnotationTypes.IsAllowed(level, altered ? name.ToLowerInvariant() : name) == (!altered && allowed));
}
