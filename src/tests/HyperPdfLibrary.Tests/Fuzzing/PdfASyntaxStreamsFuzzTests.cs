// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the resources and ordered stream parts passed to the PDF/A file syntax reader.</summary>
public sealed class PdfASyntaxStreamsFuzzTests
{
    /// <summary>Without an XObject category, the requested name cannot queue a program.</summary>
    [Test]
    public void MissingXObjectCategoryLeavesTheQueueEmpty() =>
        Gen.Bool.Sample(static empty =>
        {
            using var doc = StructureDocuments.Open(empty ? "/XObject << >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var walk = new PdfASyntaxWalk(scan) { Resources = doc.Catalog };
            PdfASyntaxStreams.QueueXObject(walk, KnownName.F);
            PdfASyntaxStreams.QueuePattern(walk, KnownName.F);
            return walk.Work.Count == 0;
        });

    /// <summary>Array entries that are not streams do not separate the remaining content. An empty page has no work.</summary>
    [Test]
    public void PageArraysRemainOneOrderedProgram() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (first, second, invalid) =>
        {
            var contents = $"/Contents [{(first ? "4 0 R" : string.Empty)} {(invalid ? "false" : string.Empty)} {(second ? "5 0 R" : string.Empty)}]";
            using var doc = StructureDocuments.OpenPage(string.Empty, contents, "<< /Length 1 >>\nstream\na\nendstream", "<< /Length 1 >>\nstream\nb\nendstream");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var walk = new PdfASyntaxWalk(scan);
            PdfASyntaxStreams.QueuePage(walk, PdfDocumentPages.GetPage(doc, 0));
            if (!walk.Work.TryPop(out var program))
            {
                return !first && !second;
            }

            return walk.Work.Count == 0 && program.Parts.Length == (first ? 1 : 0) + (second ? 1 : 0)
                && program.Parts[0].CopyRawData()[0] == (first ? 'a' : 'b') && program.Parts[^1].CopyRawData()[0] == (second ? 'b' : 'a');
        });

    /// <summary>Form, pattern and glyph content uses its own resources when set. Each program is queued once even through different resource names.</summary>
    [Test]
    public void NestedProgramsInheritResourcesAndAreQueuedOnce() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("pattern", "glyph", "form")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (kind, usable, local, resources) =>
            {
                var own = local ? "/Resources << /Local true >>" : string.Empty;
                var glyph = kind == "glyph";
                var stream = $"<< /Length 1 /Subtype /{(usable ? "Form" : "Image")} {own} >>\nstream\nq\nendstream";
                using var doc = StructureDocuments.Open(
                    "/Pattern << /Paint 4 0 R >> /XObject << /Paint 4 0 R >> /Font 5 0 R",
                    stream,
                    $"<< /Subtype /Type3 {own} {(usable ? "/CharProcs << /A 4 0 R /B false >>" : string.Empty)} >>");
                using var budget = FuzzInputs.Budget();
                using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
                var walk = new PdfASyntaxWalk(scan) { Resources = resources ? doc.Catalog : null, Font = resources ? doc.Catalog.GetDictionary(KnownName.Font) : null };
                var name = doc.Catalog.Key("Paint");
                const int passes = 2;
                for (var visit = 0; visit < passes; visit++)
                {
                    if (glyph)
                    {
                        PdfASyntaxStreams.QueueType3Glyphs(walk);
                    }
                    else if (kind == "form")
                    {
                        PdfASyntaxStreams.QueueXObject(walk, name);
                    }
                    else
                    {
                        PdfASyntaxStreams.QueuePattern(walk, name);
                    }
                }

                var expected = resources && (usable || kind == "pattern");
                return walk.Work.TryPop(out var next) ? expected && walk.Work.Count == 0 && next.Resources!.Has("Local") == local : !expected;
            },
            iter: FuzzInputs.CombinedCases);
}
