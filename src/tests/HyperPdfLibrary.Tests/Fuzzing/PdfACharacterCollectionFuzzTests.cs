// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CID system information in embedded and predefined character maps.</summary>
public sealed class PdfACharacterCollectionFuzzTests
{
    /// <summary>Embedded maps accept a single dictionary or its array form; non-string identifiers are absent.</summary>
    [Test]
    public void EmbeddedCollectionReadsFirstEntry() =>
        Gen.Select(Gen.Short, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (supplement, registry, ordering, array) =>
        {
            var entries = string.Create(CultureInfo.InvariantCulture, $"<< /Registry {(registry ? "(R)" : "/R")} /Ordering {(ordering ? "(O)" : "false")} /Supplement {supplement} >>");
            using var doc = StructureDocuments.Open(
                string.Empty,
                MiniPdf.Stream($"/CIDSystemInfo {(array ? $"[{entries} null]" : entries)}", string.Empty),
                MiniPdf.Stream("/CIDSystemInfo []", string.Empty));
            const int first = 4;
            var store = doc.Objects;
            var expected = new PdfACharacterCollection(registry ? "R" : null, ordering ? "O" : null, supplement);
            return PdfACharacterCollection.FromCMap(store, StoreReading.GetObject(store, new(first, 0)), 1) == expected
                && PdfACharacterCollection.FromCMap(store, StoreReading.GetObject(store, new(first + 1, 0)), 1) == default
                && PdfACharacterCollection.FromCMap(store, default, 1) == default;
        });

    /// <summary>Each predefined map has the collection of the edition used by its PDF/A level, and names are case-sensitive.</summary>
    [Test]
    public void NamedCollectionsMatchEveryEdition() =>
        Gen.OneOf(1, PdfAClaim.Part2, PdfAClaim.Part3, PdfAClaim.Part4).Sample(static part =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            foreach (var sample in PdfAPredefinedCMapsTests.Collections())
            {
                var supplement = part switch { 1 => sample.Pdf14, PdfAClaim.Part4 => sample.Pdf20, _ => sample.Pdf17 };
                var order = part == PdfAClaim.Part4 && sample.Ordering == "Korea1" ? "KR" : sample.Ordering;
                var expected = supplement < 0 ? default : new PdfACharacterCollection("Adobe", order, supplement);
                var name = PdfValue.FromName(store.Names.Intern(sample.Name));
                var lower = sample.Name.ToLowerInvariant();
                var unknown = PdfValue.FromName(store.Names.Intern(lower));
                if (!PdfAPredefinedCMaps.IsPredefined(sample.Name) || PdfAPredefinedCMaps.IsPredefined(lower)
                    || PdfACharacterCollection.FromCMap(store, name, part) != expected || PdfACharacterCollection.FromCMap(store, unknown, part) != default)
                {
                    return false;
                }
            }

            return true;
        });
}
