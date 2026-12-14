// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the name tables used for pre-defined PDF encodings.</summary>
public sealed class PdfASimpleEncodingFuzzTests
{
    /// <summary>MacRoman and MacExpert have different name tables. Outside a defined base, a nonnegative code maps to .notdef.</summary>
    [Test]
    public void EncodingsUseTheirOwnTablesAndBounds() =>
        Gen.Select(Gen.OneOf(KnownName.MacRomanEncoding, KnownName.MacExpertEncoding, KnownName.WinAnsiEncoding), Gen.Byte).Sample(static (baseName, code) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var value = PdfValue.FromName(baseName);
            var encoding = PdfASimpleEncoding.Read(doc.Objects, value);
            var names = baseName switch { KnownName.MacRomanEncoding => PdfAEncodingTables.MacRoman, KnownName.MacExpertEncoding => PdfAEncodingTables.MacExpert, _ => PdfAEncodingTables.WinAnsi };
            doc.Catalog.Set(KnownName.Encoding, value);
            return encoding.Name(code) == names[code] && encoding.Name(names.Length) == PdfAEncodingTables.Notdef && encoding.Name(-1) is null
                && PdfATrueTypeEncoding.Read(doc.Objects, doc.Catalog).IsStandard == (baseName != KnownName.MacExpertEncoding);
        });
}
