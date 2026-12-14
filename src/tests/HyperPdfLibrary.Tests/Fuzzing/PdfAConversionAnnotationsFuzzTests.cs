// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks visible annotation repairs and the page references retained when a hidden annotation is removed.</summary>
public sealed class PdfAConversionAnnotationsFuzzTests
{
    /// <summary>The Print annotation flag.</summary>
    private const int Print = 4;

    /// <summary>Fixing a mixed page retains the chosen normal state and removes hidden direct annotations and uncalibrated colours, without accepting unknown annotation types.</summary>
    [Test]
    public void MixedPagesKeepTheChosenAppearance() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("null", "4 0 R", "5 0 R")).Sample(static (withType, colour, parent) =>
        {
            var entries = $"/Annots [<< /F 2 /Subtype /Text >> << {(withType ? "/Subtype /Unknown" : string.Empty)} >> 4 0 R << /Subtype /Widget >>]";
            var bytes = StructureDocuments.Build(
                string.Empty,
                entries,
                $"<< /Type /Annot /Subtype /Widget /Parent {parent} /CA 0.5 {(colour ? "/IC []" : string.Empty)} /AS /shown /AP << /N << /shown 6 0 R >> /R 6 0 R >> >>",
                "<< /FT /Tx >>",
                MiniPdf.Stream("/Subtype /Form", string.Empty));
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA1B, bytes, budget.Token);
            PdfAConversionAnnotations.Apply(session, null);
            const int widgetNumber = 4;
            var widget = StructureDocuments.Dictionary(doc, widgetNumber);
            var notes = session.GetChanges();
            return !widget.ContainsKey(KnownName.IC) && widget.GetDictionary(KnownName.AP)?.GetStream(KnownName.N) is not null && session.HasProblems
                && Array.Exists(notes, static note => note.Description.Contains("colour entries", StringComparison.Ordinal)) == colour;
        });

    /// <summary>A page can keep an indirect annotations array. Only popups whose parent was removed should disappear.</summary>
    [Test]
    public void RemovingAnAnnotationRemovesOnlyItsOwnPopups() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (hidden, field, indirectArray) =>
        {
            const string array = "[null 4 0 R << /Subtype /Popup /Parent 4 0 R >> << /Subtype /Popup /Parent 3 0 R >> << /Subtype /Popup >>]";
            var bytes = StructureDocuments.Build(
                string.Empty,
                indirectArray ? "/Annots 5 0 R" : $"/Annots {array}",
                $"<< /Type /Annot /Subtype /{(field ? "Widget" : "Link")} /F {(hidden ? "2" : "4")} /Rect [0 0 0 0] >>",
                array);
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, bytes, budget.Token);
            PdfAConversionAnnotations.Apply(session, "RGB ");
            const int pageNumber = 3;
            const int total = 5;
            const int removedWithPopup = 2;
            var page = StructureDocuments.Dictionary(doc, pageNumber);
            var surviving = page.GetArray(KnownName.Annots)!;
            return page.GetRaw(KnownName.Annots).IsReference == indirectArray && surviving.GetRaw(0).IsNull
                && surviving.Count == total - (hidden && !field ? removedWithPopup : 0)
                && surviving.GetDictionary(surviving.Count - 1)!.IsName(KnownName.Subtype, KnownName.Popup);
        });

    /// <summary>Print flags are required except for exempt annotations, and colour entries survive only with an RGB intent.</summary>
    [Test]
    public void FlagsAndColoursAreRepairedSeparately() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.OneOf("Link", "Popup", "Widget"), Gen.OneOf(string.Empty, "/F 4", "/F 1"), Gen.Bool, Gen.Bool)
            .Sample(static (level, type, flags, rgb, zero) =>
            {
                const int annotationNumber = 4;
                using var doc = StructureDocuments.Open(string.Empty, $"<< /Subtype /{type} {flags} /C [] /IC [] /CA 0.5 /Rect {(zero ? "[0 0 0 0]" : "[0 0 0 1]")} >>");
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, level, [], budget.Token);
                var tally = new PdfAConversionAnnotationTally();
                PdfAConversionAnnotations.FixPage(session, default, null, tally);
                var result = PdfAConversionAnnotations.FixAnnotation(session, StructureDocuments.Dictionary(doc, annotationNumber), rgb ? "RGB " : null, tally)!;
                var requiresFlags = flags.Length > 0 || session.Part == PdfAClaim.Part1 || (type != "Popup" && !(zero && session.Part == PdfAClaim.Part4));
                return result.ContainsKey(KnownName.F) == requiresFlags && (!requiresFlags || result.GetInt32(KnownName.F) == Print)
                    && result.ContainsKey(KnownName.C) == rgb && result.ContainsKey(KnownName.IC) == rgb && tally.Transparent == (session.Part == PdfAClaim.Part1 ? 1 : 0);
            });
}
