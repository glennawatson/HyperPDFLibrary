// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character map repairs on used fonts stored inline and by reference.</summary>
public sealed class PdfUaToUnicodeRepairFuzzTests
{
    /// <summary>The number of character mappings to generate for each storage layout.</summary>
    private const int Samples = 12;

    /// <summary>Showing mapped characters or an empty string requires no replacement map.</summary>
    [Test]
    public void MappedOrEmptyStringsNeedNoRepair() =>
        Gen.OneOf(string.Empty, "AB", "a", "Z").Sample(static text =>
        {
            using var document = StructureDocuments.OpenPage(
                string.Empty,
                "/Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R",
                MiniPdf.Stream(string.Empty, $"BT /F1 12 Tf ({text}) Tj ET"),
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            using var budget = FuzzInputs.Budget();
            using var edit = StoreTransactions.BeginTransaction(document.Objects, "Check mapped characters");
            PdfUaToUnicodeRepair.Repair(document, edit, budget.Token);
            return edit.ChangedCount == 0;
        });

    /// <summary>A repair keeps mappings already supplied by the author and does not replace a direct font with no editable reference.</summary>
    /// <param name="indirectFont">Whether the font has its own object.</param>
    /// <param name="existingMap">Whether the font has a character map of its own.</param>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public void PreservesKnownTextWhenRepairingAMissingCode(bool indirectFont, bool existingMap) =>
        Gen.Char['A', 'Z'].Sample(
            character =>
            {
                var map = existingMap ? "/ToUnicode 6 0 R" : string.Empty;
                var font = $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /BaseEncoding /WinAnsiEncoding /Differences [66 /unknownGlyph] >> {map} >>";
                var resources = $"/Resources << /Font << /F1 {(indirectFont ? "5 0 R" : font)} /Missing 7 0 R >> >> /Contents 4 0 R";
                var cmap = string.Create(CultureInfo.InvariantCulture, $"1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfchar <41> <{(int)character:X4}> endbfchar");
                using var document = StructureDocuments.OpenPage(
                    string.Empty,
                    resources,
                    MiniPdf.Stream(string.Empty, "BT /F1 10 Tf (AB) Tj ET"),
                    font,
                    MiniPdf.Stream(string.Empty, cmap),
                    "null");
                var store = document.Objects;
                using var budget = FuzzInputs.Budget();
                using var edit = StoreTransactions.BeginTransaction(store, "Repair character mappings");
                PdfUaRepairs.Run(store, edit, [PdfUaRequirement.UnicodeMapping], budget.Token);
                edit.Commit();
                var page = PdfDocumentPages.GetPage(document, 0);
                var dictionary = page.Dictionary.GetDictionary(KnownName.Resources)!.GetDictionary(KnownName.Font)!.GetDictionary(store.Names.Intern("F1"u8))!;
                var result = dictionary.GetRaw(KnownName.ToUnicode);
                if (!indirectFont && !existingMap)
                {
                    return result.IsNull;
                }

                var text = PdfAToUnicode.Read(store, dictionary.Get(KnownName.ToUnicode), budget.Token);
                return result.IsReference && text.Text('A') == (existingMap ? character.ToString() : "A");
            },
            iter: Samples);
}
