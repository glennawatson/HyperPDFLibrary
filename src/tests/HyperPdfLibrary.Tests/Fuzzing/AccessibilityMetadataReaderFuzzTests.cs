// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks report metadata when expanded XMP properties are absent, empty or contain multiple values.</summary>
public sealed class AccessibilityMetadataReaderFuzzTests
{
    /// <summary>The first property value is used, empty revisions are missing, and a missing packet has no metadata.</summary>
    [Test]
    public void TheReportUsesOnlyTheFirstValue() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(string.Empty, " ", "1", "first").Array[0, FuzzInputs.MaximumTokens]).Sample(static (packet, present, values) =>
        {
            var properties = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (present)
            {
                foreach (var key in new[] { "part", "rev", "amd", "corr" })
                {
                    properties.Add($"{{{XmpMetadata.PdfUaIdNamespace}}}{key}", values);
                }

                properties.Add($"{{{XmpMetadata.DublinCoreNamespace}}}title", values);
            }

            var metadata = AccessibilityMetadataReader.Read(packet ? new([], new(properties), true) : null);
            var first = present && packet ? values.FirstOrDefault() : null;
            var nonempty = first is { Length: > 0 } ? first : null;
            return metadata.HasMetadata == packet && metadata.HasTitle == !string.IsNullOrWhiteSpace(first) && metadata.Part == (first == "1" ? 1 : null)
                && metadata.Revision == nonempty && metadata.Amendment == nonempty && metadata.Corrigendum == nonempty;
        });
}
