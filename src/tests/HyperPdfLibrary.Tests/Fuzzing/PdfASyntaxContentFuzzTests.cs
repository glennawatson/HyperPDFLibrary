// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks content arrays as a single operator stream, including font and pattern operands across stream boundaries.</summary>
public sealed class PdfASyntaxContentFuzzTests
{
    /// <summary>A font or pattern name can begin in one part and finish in the next.</summary>
    [Test]
    public void SplitOperandsUseTheWorkItemsResources() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (resources, named, stroke) =>
        {
            using var doc = StructureDocuments.Open("/Resources << /Font << /FontA << >> >> /Pattern << /P 4 0 R >> >>", MiniPdf.Stream("/PatternType 1", string.Empty));
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var walk = new PdfASyntaxWalk(scan);
            var first = new PdfStream(new(null), "/Fo"u8.ToArray());
            var second = new PdfStream(new(null), Encoding.ASCII.GetBytes($"ntA 1 Tf {(named ? "/P" : "1")} {(stroke ? "SCN" : "scn")}"));
            PdfASyntaxContent.Check(walk, new([first, second], resources ? doc.Catalog.GetDictionary(KnownName.Resources) : null));
            return (walk.Font is not null) == resources && walk.Work.Count == (resources && named ? 1 : 0);
        });

    /// <summary>A Tf finds a font only when its operand is a name and the resources have a /Font that holds it.</summary>
    [Test]
    public void FontsAreFoundOnlyThroughFontResources() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick(string.Empty, "/Resources << >>", "/Resources << /Font << /FontA << >> >> >>")),
                Gen.Const(shape.Pick("/FontA", "7"))))
            .Sample(static (entry, operand) =>
            {
                using var doc = StructureDocuments.Open(entry);
                using var budget = FuzzInputs.Budget();
                using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
                var walk = new PdfASyntaxWalk(scan);
                var content = new PdfStream(new(null), Encoding.ASCII.GetBytes($"{operand} 1 Tf"));
                PdfASyntaxContent.Check(walk, new([content], doc.Catalog.GetDictionary(KnownName.Resources)));
                return (walk.Font is not null) == (operand == "/FontA" && entry.Contains(operand, StringComparison.Ordinal));
            });

    /// <summary>A marked content operator has its language checked, inline or named, wherever the content is split.</summary>
    [Test]
    public void MarkedContentLanguagesAreCheckedAcrossParts() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Int[0, int.MaxValue])).Sample(static (invalid, named, cut) =>
        {
            var lang = invalid ? "(!)" : "(en)";
            using var doc = StructureDocuments.Open($"/Resources << /Properties << /Prop << /Lang {lang} >> >> >>");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var content = Encoding.ASCII.GetBytes($"/Span {(named ? "/Prop" : $"<< /Lang {lang} >>")} BDC EMC");
            var split = cut % (content.Length + 1);
            PdfStream[] parts = [new(new(null), content[..split]), new(new(null), content[split..])];
            PdfASyntaxContent.Check(new(scan), new(parts, doc.Catalog.GetDictionary(KnownName.Resources)));
            return (scan.Context.FailureOf(PdfARule.LanguageTagPdfA2) is not null) == invalid;
        });

    /// <summary>Failure to decode an input part does not produce valid empty content.</summary>
    [Test]
    public void ClosedStreamCannotStandInForEmptyOperators() =>
        Gen.Byte.Sample(static value =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            try
            {
                PdfASyntaxContent.Check(new(scan), new([PdfAFontStreamsFuzzTests.ClosedStream(value)], null));
                return false;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        });
}
