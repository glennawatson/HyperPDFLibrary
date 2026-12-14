// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks namespace-specific standard tag spellings and preserves private tag names.</summary>
public sealed class PdfStructureTypesFuzzTests
{
    /// <summary>Each advertised name resolves and round-trips, and changing any byte to a private spelling does not alias a standard tag.</summary>
    [Test]
    public void StandardNameTablesMatchTheirNamespace() =>
        Gen.Select(Gen.OneOf(null, PdfStructureTypes.Pdf17Namespace, PdfStructureTypes.Pdf20Namespace, "urn:custom"), Gen.Char['a', 'z']).Sample(static (uri, suffix) =>
        {
            var names = PdfStructureTypes.GetStandardNames(uri);
            foreach (var name in names)
            {
                var bytes = Encoding.UTF8.GetBytes(name);
                var type = PdfStructureTypes.Find(bytes);
                var changed = Encoding.UTF8.GetBytes($"{name}_{suffix}");
                if (type == PdfStructureType.Unknown || PdfStructureTypes.GetSpelling(bytes) != name || PdfStructureTypes.Find(changed) != PdfStructureType.Unknown
                    || !PdfStructureTypes.IsStandardIn(type, PdfStructureTypes.GetNamespaceFlags(uri)))
                {
                    return false;
                }
            }

            return names.IsEmpty == (uri == "urn:custom") && PdfStructureTypes.Find([]) == PdfStructureType.Unknown
                && names.Contains("Artifact", StringComparer.Ordinal) == (uri == PdfStructureTypes.Pdf20Namespace);
        });

    /// <summary>Unknown enum values carry no role, grouping or level and unusually long private names stay private.</summary>
    [Test]
    public void PrivateNamesHaveNoStandardMeaning() =>
        Gen.Int[1, int.MaxValue].Sample(static magnitude =>
        {
            var unknown = (PdfStructureType)(-magnitude);
            var longName = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"PrivateTaggedPdfStructureElementNumber{magnitude}");
            var bytes = Encoding.UTF8.GetBytes(longName);
            return PdfStructureTypes.Find(bytes) == PdfStructureType.Unknown && PdfStructureTypes.GetSpelling(bytes) == longName
                && PdfStructureTypes.GetRole(unknown) == PdfSemanticRole.Unknown && PdfStructureTypes.GetHeadingLevel(unknown) == 0 && !PdfStructureTypes.IsGrouping(unknown);
        });

    /// <summary>Private names of any byte length retain their spelling, even when their length matches a known tag.</summary>
    [Test]
    public void UnknownSpellingsAreReturnedVerbatim() =>
        Gen.Byte.Sample(static length =>
        {
            const int longestTag = 16;
            foreach (var count in new[] { 0, 1, longestTag, length })
            {
                var name = new string('z', count);
                var bytes = Encoding.UTF8.GetBytes(name);
                if (PdfStructureTypes.Find(bytes) != PdfStructureType.Unknown || PdfStructureTypes.GetSpelling(bytes) != name)
                {
                    return false;
                }
            }

            var heading = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"H1{length}");
            return PdfStructureTypes.Find(Encoding.UTF8.GetBytes(heading)) == PdfStructureType.NumberedHeading;
        });
}
