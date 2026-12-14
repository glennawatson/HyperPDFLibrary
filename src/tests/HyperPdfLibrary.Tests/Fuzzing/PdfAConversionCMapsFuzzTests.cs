// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which composite font character maps a conversion can retain without supplying an external map.</summary>
public sealed class PdfAConversionCMapsFuzzTests
{
    /// <summary>PDF/A-1 accepts an embedded map and the two identity names, including when the name identifies a base map.</summary>
    [Test]
    public void OnlyPartOneRequiresEmbeddedCharacterMaps() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("null", "/Identity-H", "/Identity-V", "/Foreign", "5 0 R")))).Sample(static (early, embedded, name) =>
        {
            using var doc = StructureDocuments.Open(
                $"/Other 6 0 R /Subtype /Type0 /Encoding {(embedded ? "4 0 R" : name)}",
                MiniPdf.Stream($"/UseCMap {name}", string.Empty),
                MiniPdf.Stream(string.Empty, string.Empty),
                "[0]");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, early ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionCMaps.Check(session);
            return session.HasProblems == (early && (name == "/Foreign" || (!embedded && name == "null")));
        });
}
