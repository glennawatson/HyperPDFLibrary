// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which text-showing operators paint with a transparent fill or stroke.</summary>
public sealed class PdfAPaintOperatorsFuzzTests
{
    /// <summary>The clipping bit does not change whether fill or stroke paints. Omitted graphics state entries keep their previous values.</summary>
    [Test]
    public void TextAndPathTransparencyFollowThePaintChannels() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("(x) Tj", "(x) '", "1 1 (x) \"", "[(x)] TJ", "B", "S", "f")),
            Gen.Const(shape.Range(0, 0x7)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (operatorText, mode, fill, stroke, mask) =>
                {
                    var channels = $"/ca {(fill ? "0.5" : "1")} /CA {(stroke ? "0.5" : "1")}";
                    var resources = $"/Resources << /ExtGState << /G << {channels} >> /M << /SMask {(mask ? "<< >>" : "/None")} >> >> >>";
                    var content = string.Create(CultureInfo.InvariantCulture, $"/G gs /M gs {mode} Tr {operatorText}");
                    using var doc = StructureDocuments.OpenPage(string.Empty, $"/Contents 4 0 R {resources}", MiniPdf.Stream(string.Empty, content));
                    using var budget = FuzzInputs.Budget();
                    var paints = mode & 0b11;
                    var expected = operatorText switch
                    {
                        "B" => fill || stroke || mask,
                        "S" => stroke || mask,
                        "f" => fill || mask,
                        _ => (paints is 0 or 0b10 && (fill || mask)) || (paints is 1 or 0b10 && (stroke || mask)),
                    };
                    return PdfATransparencyUse.PageUses(new(doc, PdfALevel.PdfA4, budget.Token), PdfDocumentPages.GetPage(doc, 0)) == expected;
                },
                iter: FuzzInputs.CombinedCases);
}
