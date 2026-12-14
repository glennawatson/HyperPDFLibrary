// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inherited rich and plain text field values, including cycles and local overrides.</summary>
public sealed class WtpdfFieldScanFuzzTests
{
    /// <summary>The local plain text written as a PDF string.</summary>
    private const string PlainText = "(abc)";

    /// <summary>A nonstring, nonname entry.</summary>
    private const string BooleanValue = "false";

    /// <summary>The closest plain string must match the rich text for a text field; other field types are not judged.</summary>
    [Test]
    public void WidgetInheritsFieldValuesIndependently() =>
        Gen.Select(Gen.OneOf("/Tx", "/Btn", BooleanValue), Gen.OneOf(PlainText, BooleanValue, "null"), Gen.OneOf(PlainText, "(xyz)", BooleanValue, "null"), Gen.Bool)
            .Sample(static (type, rich, plain, local) =>
            {
                var child = new PdfDictionary(null);
                using var document = StructureDocuments.Open(string.Empty, $"<< /FT {type} /RV {rich} /V {plain} /Parent 4 0 R >>");
                const int fieldNumber = 4;
                child.Set(KnownName.Parent, PdfValue.FromDictionary(StructureDocuments.Dictionary(document, fieldNumber)));
                if (local)
                {
                    child.Set(KnownName.V, PdfValue.FromString("abc"u8.ToArray()));
                }

                var findings = new List<PdfWtpdfFinding>();
                WtpdfFieldScan.Check(document.Objects.Names, child, findings);
                return findings.Exists(static row => row.Clause == "8.10.3.3") == (type == "/Tx" && rich == PlainText && !local && plain != rich);
            });
}
