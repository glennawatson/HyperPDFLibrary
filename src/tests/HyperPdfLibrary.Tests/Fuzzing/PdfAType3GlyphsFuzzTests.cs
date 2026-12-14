// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a page uses transparency only when the text selects a glyph procedure that paints with it.</summary>
public sealed class PdfAType3GlyphsFuzzTests
{
    /// <summary>A text string too long for the stack buffer.</summary>
    private const int LongLength = 300;

    /// <summary>Text arrays, literal strings and hex strings all select the same encoded glyph. Numeric operands and absent characters draw no glyph procedure.</summary>
    [Test]
    public void OnlyTheShownProcedureContributesTransparency() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("hex", "literal", "array", "quote", "spacing", "number", "invalidArray")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (operation, encoded, local, drawn, longText) =>
                {
                    var literal = new string(drawn ? 'A' : 'B', longText ? LongLength : 1);
                    var hex = Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(literal));
                    var show = operation switch
                    {
                        "hex" => $"<{hex}> Tj",
                        "literal" => $"({literal}) Tj",
                        "array" => $"[() 1 <{hex}>] TJ",
                        "quote" => $"({literal}) '",
                        "spacing" => $"1 1 ({literal}) \"",
                        "number" => "1 Tj",
                        _ => "(A) TJ",
                    };
                    const string state = "/ExtGState << /Fade << /ca 0.5 >> >>";
                    var fontResources = local ? $"/Resources << {state} >>" : string.Empty;
                    var encoding = encoded ? "/Encoding << /Differences [65 /Visible] >>" : string.Empty;
                    using var doc = StructureDocuments.OpenPage(
                        string.Empty,
                        $"/Resources << /Font << /T 4 0 R >> {(local ? string.Empty : state)} >> /Contents 5 0 R",
                        $"<< /Subtype /Type3 {fontResources} {encoding} /CharProcs << /Visible 6 0 R >> >>",
                        MiniPdf.Stream(string.Empty, $"BT /T 12 Tf {show} ET"),
                        MiniPdf.Stream(string.Empty, "/Fade gs 0 0 1 1 re f"));
                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                    var transparent = PdfATransparencyUse.PageUses(context, PdfDocumentPages.GetPage(doc, 0));
                    return transparent == (encoded && drawn && operation is not ("number" or "invalidArray"));
                },
                iter: FuzzInputs.CombinedCases);
}
