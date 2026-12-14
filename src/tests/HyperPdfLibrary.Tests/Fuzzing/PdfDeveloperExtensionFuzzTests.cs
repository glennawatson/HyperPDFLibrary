// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Extensions;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the supported PDF 1.7 and PDF 2.0 declaration shapes.</summary>
public sealed class PdfDeveloperExtensionFuzzTests
{
    /// <summary>The number of generated declaration sets.</summary>
    private const int Samples = 32;

    /// <summary>Membership depends on both prefix and level, not on the position of an array entry.</summary>
    [Test]
    public void MatchesPrefixAndLevel() =>
        Gen.Select(Gen.Byte, Gen.String, Gen.String).Sample(
            static (level, url, revision) =>
            {
                var dictionary = string.Create(CultureInfo.InvariantCulture, $"<< /BaseVersion /2.0 /ExtensionLevel {level} >>");
                var declared = new PdfDeveloperExtension("AB", "2.0", level, url) { Revision = revision };
                foreach (var value in new[] { dictionary, $"[null {dictionary}]" })
                {
                    using var document = StructureDocuments.Open($"/Extensions << /AB {value} >>");
                    var catalog = document.Catalog;
                    var names = document.Objects.Names;
                    if (!declared.IsDeclaredIn(catalog, names) || (declared with { ExtensionLevel = level + 1 }).IsDeclaredIn(catalog, names)
                        || (declared with { Prefix = "CD" }).IsDeclaredIn(catalog, names))
                    {
                        return false;
                    }
                }

                using var absent = StructureDocuments.Open(string.Empty);
                return !declared.IsDeclaredIn(absent.Catalog, absent.Objects.Names) && declared.Url == url && declared.Revision == revision && declared.BaseVersion == "2.0";
            },
            iter: Samples);
}
