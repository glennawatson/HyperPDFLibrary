// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks content equivalence for colour definitions rather than comparing their object numbers.</summary>
public sealed class PdfAEquivalenceFuzzTests
{
    /// <summary>Two self-referential colour definitions compare without expanding either reference indefinitely.</summary>
    [Test]
    public void EquivalentCyclesAreBounded() =>
        Gen.Bool.Sample(static array =>
        {
            using var doc = StructureDocuments.Open(string.Empty, array ? "[4 0 R]" : "<< /K 4 0 R >>", array ? "[5 0 R]" : "<< /K 5 0 R >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            const int left = 4;
            return PdfAEquivalence.AreEquivalent(state, PdfValue.FromReference(new(left, 0)), PdfValue.FromReference(new(left + 1, 0)));
        });

    /// <summary>Arrays compare in order, dictionaries by key, strings by bytes, and numeric values independent of spelling.</summary>
    [Test]
    public void NestedValuesCompareSymmetrically() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("1", "2", "true", "(x)", "<78>", "[1]", "[true]", "<< /K 1 >>", "null")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (value, changed, extraKey, longer) =>
            {
                var equivalent = value switch { "1" => "1.0", "(x)" => "<78>", "<78>" => "(x)", "<< /K 1 >>" => "<< /Other null /K 1.0 >>", _ => value };
                using var doc = StructureDocuments.Open(
                    string.Empty,
                    $"<< /K [{value}] /Other null >>",
                    $"<< {(extraKey ? "/Extra /Yes" : string.Empty)} /K [6 0 R {(longer ? "null" : string.Empty)}] >>",
                    changed ? "/Changed" : equivalent);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                const int first = 4;
                var original = PdfValue.FromReference(new(first, 0));
                var candidate = PdfValue.FromReference(new(first + 1, 0));
                var expected = !changed && !extraKey && !longer;
                return PdfAEquivalence.AreEquivalent(state, original, candidate) == expected && PdfAEquivalence.AreEquivalent(state, candidate, original) == expected;
            });

    /// <summary>Filter metadata does not change stream content. Different decoded data, an unreadable stream or a different colour entry does.</summary>
    [Test]
    public void StreamsCompareAfterDecoding() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (different, differentKey, failedLeft, failedRight) =>
        {
            using var doc = StructureDocuments.Open(
                string.Empty,
                MiniPdf.Stream(failedLeft ? "/Filter /Unknown /N 1" : "/N 1", "A"),
                MiniPdf.Stream($"/N {(differentKey ? "2" : "1")} /Filter /{(failedRight ? "Unknown" : "ASCIIHexDecode")} /DecodeParms << >>", different ? "42>" : "41>"));
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            const int first = 4;
            var left = PdfValue.FromReference(new(first, 0));
            var right = PdfValue.FromReference(new(first + 1, 0));
            return PdfAEquivalence.AreEquivalent(state, left, left) && PdfAEquivalence.AreEquivalent(state, left, right) == !(different || differentKey || failedLeft || failedRight);
        });
}
