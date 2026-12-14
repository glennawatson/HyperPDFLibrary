// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page content classification, script discovery and the streaming visitor against the document's annotations.</summary>
public sealed class PdfDocumentContentFuzzTests
{
    /// <summary>The first script size that uses the pooled character buffer.</summary>
    private const int LongScript = 257;

    /// <summary>The number of generated document reads.</summary>
    private const int Samples = 32;

    /// <summary>Visiting scripts and collecting them gives the same order. A visitor may stop at any of the four field events.</summary>
    [Test]
    public void ScriptVisitorStopsAtTheRequestedEvent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (extra, longText, parent) =>
        {
            var code = new string('x', longText ? LongScript + extra : 1);
            const string actions = "/AA << /K << /JS (key) >> /F << /JS (format) >> /V << /JS 5 0 R >> /C << /JS (calc) >> >>";
            const string annotations = "/Annots [null << /Subtype /Link >> << /Subtype /Widget /Parent 6 0 R >> << /Subtype /Widget /AA << /K << /JS () >> >> >>";
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [] >>",
                $"{annotations} << /Subtype /Widget {(parent ? "/Parent 4 0 R" : actions)} >>]",
                $"<< {actions} >>",
                string.Create(CultureInfo.InvariantCulture, $"<< /Length {code.Length} >>\nstream\n{code}\nendstream"),
                "<< /Parent 6 0 R >>");
            using var budget = FuzzInputs.Budget();
            List<string> all = [];
            PdfDocumentContent.GetWidgetScripts(doc, -1, all);
            PdfDocumentContent.GetWidgetScripts(doc, 0, all);
            string[] expected = ["key", "format", code, "calc"];
            if (!all.SequenceEqual(expected))
            {
                return false;
            }

            for (var stop = 0; stop <= expected.Length; stop++)
            {
                List<string> seen = [];
                var visitor = new Visitor(seen, stop);
                var finished = PdfDocumentContent.VisitWidgetScripts(doc, 0, ref visitor, budget.Token);
                if (finished != (stop > 0) || !seen.SequenceEqual(expected.Take(stop == 0 ? expected.Length : stop)))
                {
                    return false;
                }
            }

            return !PdfDocumentContent.HasXfaForm(doc);
        });

    /// <summary>Form flags, named script counts and annotation scans distinguish absent data, direct leaves and trees with children.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task ScansOnlyTheRequestedPageAndNameTree() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (present, nested, xfa) =>
            {
                const string leaf = "<< /Names [(name) << /JS (code) >>] >>";
                var tree = nested ? $"<< /Kids [{leaf}] >>" : leaf;
                var forms = xfa ? "/AcroForm << /XFA [] >>" : string.Empty;
                using var doc = StructureDocuments.OpenPage(
                    present ? $"{forms} /Names << /JavaScript {tree} >>" : string.Empty,
                    present ? "/Annots [null << /Subtype /Link >> << /Subtype /3D >> << /Subtype /Movie >> << /Subtype /RichMedia >> << /Subtype /Sound >> << /Subtype /Screen >>]" : string.Empty);
                using var budget = FuzzInputs.Budget();
                await Assert.That(PdfDocumentContent.HasXfaForm(doc)).IsEqualTo(present && xfa);
                await Assert.That(PdfDocumentContent.GetJavaScriptActionCount(doc)).IsEqualTo(present ? 1 : 0);
                await Assert.That(PdfDocumentContent.HasJavaScriptActions(doc)).IsEqualTo(present);
                var result = await PdfDocumentContent.ScanAnnotationsAsync(doc, 0, budget.Token);
                await Assert.That(result).IsEqualTo(present ? PdfAnnotationContent.Multimedia | PdfAnnotationContent.ThreeD : PdfAnnotationContent.None);
                await Assert.That(await PdfDocumentContent.ScanAnnotationsAsync(doc, -1, budget.Token)).IsEqualTo(PdfAnnotationContent.None);
                await Assert.That(() => PdfDocumentContent.ScanAnnotationsAsync(doc, 0, new(true)).AsTask()).Throws<OperationCanceledException>();
            },
            iter: Samples);

    /// <summary>Only sound, movie, screen, rich media and 3D annotations count as content; every other known name does not.</summary>
    [Test]
    public void EveryAnnotationSubtypeIsClassified() =>
        Gen.Shuffle(Enum.GetValues<KnownName>()).SampleAsync(
            static async subtypes =>
            {
                using var doc = StructureDocuments.OpenPage(string.Empty, string.Empty);
                var annotations = new PdfArray(doc.Objects);
                foreach (var subtype in subtypes)
                {
                    var annotation = new PdfDictionary(doc.Objects);
                    annotation.Set(KnownName.Subtype, PdfValue.FromName(subtype));
                    annotations.Add(PdfValue.FromDictionary(annotation));
                }

                PdfDocumentPages.GetPage(doc, 0).Dictionary.Set(KnownName.Annots, PdfValue.FromArray(annotations));
                using var budget = FuzzInputs.Budget();
                var result = await PdfDocumentContent.ScanAnnotationsAsync(doc, 0, budget.Token);
                await Assert.That(result).IsEqualTo(PdfAnnotationContent.Multimedia | PdfAnnotationContent.ThreeD);
            },
            iter: Samples);

    /// <summary>The resource scan finds unsupported image filters within the form depth limit and ignores non-images.</summary>
    [Test]
    public void ImageResourceTraversalHonoursTheNestingLimit() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (deep, unknown, missing) =>
        {
            const string form = "<< /Subtype /Form /Resources << /XObject << /next 5 0 R >> >> /Length 0 >>\nstream\n\nendstream";
            const string next = "<< /Subtype /Form /Resources << /XObject << /next 6 0 R >> >> /Length 0 >>\nstream\n\nendstream";
            const string last = "<< /Subtype /Form /Resources << /XObject << /next 7 0 R >> >> /Length 0 >>\nstream\n\nendstream";
            var image = $"<< /Subtype /Image /Filter /{(unknown ? "UnknownFilter" : "FlateDecode")} /Length 0 >>\nstream\n\nendstream";
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                missing ? "/Resources << >>" : "/Resources << /XObject << /bad 42 /form 4 0 R >> >>",
                form,
                next,
                deep ? last : image,
                image);
            return !PdfDocumentContent.HasUnreadableImages(doc, -1) && PdfDocumentContent.HasUnreadableImages(doc, 0) == (!missing && !deep && unknown);
        });

    /// <summary>Collects scripts up to a requested event.</summary>
    /// <param name="seen">The scripts visited.</param>
    /// <param name="stop">How many calls to accept, or zero to read every script.</param>
    private readonly struct Visitor(List<string> seen, int stop) : IWidgetScriptVisitor
    {
        /// <inheritdoc/>
        bool IWidgetScriptVisitor.Visit(ReadOnlySpan<char> script)
        {
            seen.Add(script.ToString());
            return seen.Count == stop;
        }
    }
}
