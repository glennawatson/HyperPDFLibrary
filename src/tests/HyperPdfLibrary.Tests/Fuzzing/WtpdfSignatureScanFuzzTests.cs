// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks alternative text in signature appearance streams.</summary>
public sealed class WtpdfSignatureScanFuzzTests
{
    /// <summary>An inherited signature field type.</summary>
    private const string SignatureParent = "/Parent << /FT /Sig >>";

    /// <summary>A redrawn signature can use either a direct or a named description at any marked content depth.</summary>
    [Test]
    public void OutermostDescriptionSurvivesNestedGroups() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (depth, named, outside, innerAlt) =>
        {
            var groups = string.Concat(Enumerable.Repeat("/Span BMC ", depth));
            var ends = string.Concat(Enumerable.Repeat("EMC ", depth));
            var described = named ? "/Span /A BDC " : "/Span << /Alt (signature) >> BDC ";
            var content = $"EMC {described}{groups}{(innerAlt ? described : "/Span BMC ")}S EMC {ends}S EMC {(outside ? "S" : "q Q")}";
            return HasFinding(SignatureParent, "/Properties << /A << /Alt (signature) >> >>", content) == outside;
        });

    /// <summary>Only graphics in a signature appearance require a description; image and form XObjects differ.</summary>
    /// <param name="paint">The drawing operator and operands.</param>
    /// <param name="graphic">Whether it paints a graphic.</param>
    [Test]
    [Arguments("f", true)]
    [Arguments("f*", true)]
    [Arguments("s", true)]
    [Arguments("B", true)]
    [Arguments("B*", true)]
    [Arguments("b", true)]
    [Arguments("b*", true)]
    [Arguments("/S sh", true)]
    [Arguments("/I Do", true)]
    [Arguments("/F Do", false)]
    [Arguments("/Missing Do", false)]
    [Arguments("q Q", false)]
    public void OnlyPaintedGraphicsRequireAlternativeText(string paint, bool graphic) =>
        Gen.Select(Gen.OneOf("/FT /Sig", "/FT /Tx", SignatureParent, string.Empty, "/Parent 4 0 R"), Gen.OneOf("1", "<< >>", "/Absent")).Sample((field, operand) =>
            HasFinding(field, "/XObject << /I 6 0 R /F 7 0 R >>", $"/Span {operand} BDC {paint} EMC") == (graphic && field is SignatureParent or "/FT /Sig"));

    /// <summary>Missing resource dictionaries cannot supply named alternate text or paint a named image.</summary>
    [Test]
    public void MissingResourcesDoNotResolveNames() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (resources, path) =>
            HasFinding(SignatureParent, resources ? string.Empty : null, $"/Span /Missing BDC /I Do {(path ? "S" : string.Empty)} EMC") == path);

    /// <summary>Runs the scan on a widget with a normal appearance.</summary>
    /// <param name="field">The widget's field entries.</param>
    /// <param name="resources">The appearance's resource entries.</param>
    /// <param name="content">The appearance's content stream.</param>
    /// <returns>Whether a graphic lacks a description.</returns>
    private static bool HasFinding(string field, string? resources, string content)
    {
        using var document = StructureDocuments.OpenPage(
            string.Empty,
            "/Annots [null << /Subtype /Text >> << /Subtype /Widget /FT /Sig >> 4 0 R]",
            $"<< /Subtype /Widget {field} /AP << /N 5 0 R >> >>",
            MiniPdf.Stream(resources is null ? string.Empty : $"/Resources << {resources} >>", content),
            MiniPdf.Stream("/Subtype /Image", string.Empty),
            MiniPdf.Stream("/Subtype /Form", string.Empty));
        using var budget = FuzzInputs.Budget();
        List<PdfWtpdfFinding> findings = [];
        WtpdfSignatureScan.Run(document, findings, budget.Token);
        return findings is [{ Clause: "8.10.3.5" }];
    }
}
