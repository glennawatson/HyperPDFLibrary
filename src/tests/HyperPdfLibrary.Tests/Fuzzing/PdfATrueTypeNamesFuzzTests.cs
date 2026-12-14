// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which encodings can supply a non-symbolic TrueType program's glyph names.</summary>
public sealed class PdfATrueTypeNamesFuzzTests
{
    /// <summary>The Macintosh Roman encoding.</summary>
    private const string Roman = "MacRomanEncoding";

    /// <summary>The Windows ANSI encoding.</summary>
    private const string Ansi = "WinAnsiEncoding";

    /// <summary>The maximum one-byte glyph code.</summary>
    private const int LastCode = byte.MaxValue;

    /// <summary>A dictionary starts with its named table, applies valid differences, and fills remaining missing entries from StandardEncoding.</summary>
    [Test]
    public void DifferencesOverrideOnlyTheSelectedCode() =>
        Gen.Select(Gen.OneOf(Ansi, Roman, "MacExpertEncoding", "Other"), Gen.Int[-1, LastCode + 1], Gen.Bool, Gen.Bool).Sample(static (name, code, direct, remove) =>
        {
            var difference = remove ? PdfAEncodingTables.Notdef : "Replacement";
            var value = direct ? $"/{name}" : string.Create(CultureInfo.InvariantCulture, $"<< /BaseEncoding /{name} /Differences [{code} /{difference}] >>");
            using var doc = StructureDocuments.Open($"/Encoding {value}");
            var encoding = doc.Catalog.Get(KnownName.Encoding);
            var names = PdfATrueTypeNames.Build(doc.Objects, encoding);
            var valid = !direct || name is Ansi or Roman;
            if (names is null || !PdfATrueTypeNames.CanBuild(encoding))
            {
                return !valid && names is null && !PdfATrueTypeNames.CanBuild(encoding);
            }

            var baseline = name switch
            {
                Ansi => PdfAEncodingTables.WinAnsi,
                Roman => PdfAEncodingTables.MacRoman,
                "MacExpertEncoding" => PdfAEncodingTables.MacExpert,
                _ => PdfAEncodingTables.Standard,
            };
            for (var i = 0; i < names.Length; i++)
            {
                var expected = !direct && code == i ? difference : baseline[i];
                if (names[i] != (!direct && expected == PdfAEncodingTables.Notdef ? PdfAEncodingTables.Standard[i] : expected))
                {
                    return false;
                }
            }

            return valid && names.Length == LastCode + 1;
        });
}
