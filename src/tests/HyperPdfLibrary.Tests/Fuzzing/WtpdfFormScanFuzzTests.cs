// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a Form counts only direct object kids that refer to widgets.</summary>
public sealed class WtpdfFormScanFuzzTests
{
    /// <summary>The first extra object is a widget.</summary>
    private const int WidgetObject = 4;

    /// <summary>References to non-widgets, missing objects and marked content do not add widgets.</summary>
    [Test]
    public void OnlyDirectWidgetObjectsCount() =>
        Gen.OneOf(0, WidgetObject, WidgetObject + 1, WidgetObject - 1).Array[0, FuzzInputs.MaximumTokens].Sample(static numbers =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< /Subtype /Widget >>", "false");
            var form = WtpdfTableScanFuzzTests.Element("Form");
            form.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, 0, default, default));
            foreach (var number in numbers)
            {
                form.AddKid(new(PdfStructureKidKind.Object, null, 0, -1, new PdfObjectId(number, 0), default));
            }

            List<PdfWtpdfFinding> findings = [];
            WtpdfFormScan.Check(form, doc.Objects, findings);
            return findings.Count == (numbers.Count(static n => n == WidgetObject) > 1 ? 1 : 0);
        });
}
