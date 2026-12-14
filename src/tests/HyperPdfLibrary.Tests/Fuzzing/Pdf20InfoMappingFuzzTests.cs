// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Metadata;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the conversion compares document authors with the ordered XMP creator list.</summary>
public sealed class Pdf20InfoMappingFuzzTests
{
    /// <summary>Both date keys may remain in the information dictionary. Any other key keeps the dictionary from being dates-only.</summary>
    [Test]
    public void DatesOnlyClassificationDependsOnKeysNotValues() =>
        Gen.Int.Sample(static value =>
        {
            var info = new PdfDictionary(null);
            var item = PdfValue.FromInteger(value);
            info.Set(KnownName.CreationDate, item);
            info.Set(KnownName.ModDate, item);
            if (!Pdf20InfoMapping.OnlyDates(info))
            {
                return false;
            }

            info.Set(KnownName.Title, item);
            return !Pdf20InfoMapping.OnlyDates(info);
        });

    /// <summary>The comparison preserves the order and spelling of every creator and distinguishes no creators from an empty name.</summary>
    [Test]
    public void AuthorsKeepTheirOrder() =>
        Gen.String.Array.Sample(static authors =>
        {
            var key = XmpMetadata.Key(XmpMetadata.DublinCoreNamespace, "creator");
            var properties = new Dictionary<string, string[]>(StringComparer.Ordinal) { [key] = authors };
            var metadata = new XmpMetadata([], properties.AsReadOnly(), true);
            var mapping = Pdf20InfoMapping.All.Single(static entry => entry.Key == KnownName.Author);
            return mapping.Existing(metadata) == (authors.Length == 0 ? null : string.Join("; ", authors));
        });
}
