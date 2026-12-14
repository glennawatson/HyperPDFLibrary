// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how namespace dictionaries identify the namespace for a structure type.</summary>
public sealed class StructureRoleMapperFuzzTests
{
    /// <summary>A missing or non-string namespace URI is empty, also on a repeated lookup.</summary>
    [Test]
    public void UriLookupDoesNotInventAMissingNamespace() =>
        Gen.OneOf("(urn:one)", "()", "null", "/Name").Sample(static uri =>
        {
            using var doc = StructureDocuments.Open($"/NS {uri}");
            var names = doc.Objects.Names;
            var mapper = new StructureRoleMapper(new(names), names, null);
            var expected = uri == "(urn:one)" ? "urn:one" : string.Empty;
            return mapper.GetUri(doc.Catalog) == expected && mapper.GetUri(doc.Catalog) == expected;
        });
}
