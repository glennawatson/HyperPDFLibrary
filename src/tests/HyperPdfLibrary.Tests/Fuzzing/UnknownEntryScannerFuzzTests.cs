// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Extensions;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how extension keys are classified and how far their values are inspected.</summary>
public sealed class UnknownEntryScannerFuzzTests
{
    /// <summary>The number of values inspected including the outer container.</summary>
    private const int Budget = 512;

    /// <summary>The last depth inspected by the scanner.</summary>
    private const int Depth = 8;

    /// <summary>The stream containing the unreadable value.</summary>
    private const int Container = 4;

    /// <summary>The unknown entry's referenced object.</summary>
    private const int Compressed = 5;

    /// <summary>The number of generated documents per test.</summary>
    private const int Samples = 32;

    /// <summary>Only a leading run of one to eight uppercase letters and digits is a developer prefix.</summary>
    [Test]
    public void PrefixGrammar() =>
        Gen.Select(Gen.String, Gen.OneOf([string.Empty, "A", "A0", "A!9", "a", "12345678", "123456789"])).Sample(static (suffix, prefix) =>
        {
            var expected = prefix.Length is > 0 and <= Depth && prefix.All(static c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) ? prefix : null;
            return UnknownEntryScanner.DeveloperPrefix($"{prefix}_{suffix}") == expected && UnknownEntryScanner.DeveloperPrefix(prefix) is null;
        });

    /// <summary>Filters known keys, keeps each unknown key's owner and distinguishes declared from private prefixes.</summary>
    [Test]
    public void CatalogAndPageKeys() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (id, declared) =>
            {
                var prefix = string.Create(CultureInfo.InvariantCulture, $"A{id}");
                var declarations = declared ? $"/Extensions << /{prefix} << >> >>" : string.Empty;
                using var document = StructureDocuments.OpenPage($"{declarations} /{prefix}_Note [1 true] /Plain << /Bad 99 0 R >>", "/PageNote [99 0 R]");
                var entries = PdfDocumentExtensionDeclarations.FindUnknownEntries(document);
                var marked = entries.Single(entry => entry.Key == $"{prefix}_Note");
                var plain = entries.Single(static entry => entry.Key == "Plain");
                var page = entries.Single(static entry => entry.Key == "PageNote");
                return marked == new PdfUnknownEntry(PdfEntryOwner.Catalog, null, $"{prefix}_Note", PdfKind.Array, true, true, declared)
                    && plain == new PdfUnknownEntry(PdfEntryOwner.Catalog, null, "Plain", PdfKind.Dictionary, false, false, false)
                    && page == new PdfUnknownEntry(PdfEntryOwner.Page, 0, "PageNote", PdfKind.Array, false, false, false)
                    && PdfKnownKeys.Page.Contains("Parent", StringComparer.Ordinal) && PdfKnownKeys.Catalog.Contains("Pages", StringComparer.Ordinal);
            },
            iter: Samples);

    /// <summary>The scanner inspects at most its value budget, across siblings as well as within a single branch.</summary>
    [Test]
    public void WideEntriesStopAtBudget() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (array, inside) =>
            {
                var count = Budget - 1 - (inside ? 1 : 0);
                var values = array
                    ? string.Join(' ', Enumerable.Repeat("0", count))
                    : string.Join(' ', Enumerable.Range(0, count).Select(static i => string.Create(CultureInfo.InvariantCulture, $"/K{i} 0")));
                var body = array ? $"[{values} 99 0 R]" : $"<< {values} /Tail 99 0 R >>";
                using var document = StructureDocuments.Open($"/Wide {body}");
                return PdfDocumentExtensionDeclarations.FindUnknownEntries(document).Single().ParsedCleanly != inside;
            },
            iter: Samples);

    /// <summary>A missing reference at the last inspected depth is reported; one below it is outside the scan.</summary>
    [Test]
    public void NestedEntriesStopAtDepth() =>
        Gen.Bool.Sample(
            static beyond =>
            {
                var depth = Depth + (beyond ? 1 : 0);
                using var document = StructureDocuments.Open($"/Deep {new string('[', depth)}99 0 R{new string(']', depth)}");
                return PdfDocumentExtensionDeclarations.FindUnknownEntries(document).Single().ParsedCleanly == beyond;
            },
            iter: Samples);

    /// <summary>An object stream over the configured decoding limit gives a damaged entry rather than aborting the scan.</summary>
    [Test]
    public void OverBudgetObjectStreamIsRecorded() =>
        Gen.Int[1, Container].Sample(
            static limit =>
            {
                const string ObjectStream = "<< /Type /ObjStm /N 1 /First 4 /Length 11 /Filter /ASCIIHexDecode >>\nstream\n3520302031>\nendstream";
                var file = StructureDocuments.Build("/Broken 5 0 R", string.Empty, ObjectStream);
                using var document = PdfDocumentReader.OpenWith(file, new PdfOpenOptions { MaxDecompressedBytes = limit });
                document.Objects.XrefState.Set(Compressed, XrefEntryType.Compressed, Container, 0);
                var entry = PdfDocumentExtensionDeclarations.FindUnknownEntries(document).Single();
                return entry.ValueKind == PdfKind.Null && !entry.ParsedCleanly;
            },
            iter: Samples);
}
