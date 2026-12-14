// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which normal appearance is retained for annotations with a stream or a dictionary of states.</summary>
public sealed class PdfAConversionAppearancesFuzzTests
{
    /// <summary>Object number of the annotation under test.</summary>
    private const int AnnotationNumber = 4;

    /// <summary>The annotation subtype used by fields.</summary>
    private const string Widget = "Widget";

    /// <summary>A normal appearance that is an indirect stream.</summary>
    private const string StreamKind = "stream";

    /// <summary>An ordinary annotation needs one displayed stream. A button instead needs a dictionary of states.</summary>
    [Test]
    public void NormalAppearanceHasTheShapeRequiredByItsField() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(StreamKind, "selected", "single", "ambiguous", "empty", "invalid")))).Sample(
            static (button, state, extras, kind) =>
            {
                var normal = kind switch
                {
                    StreamKind => "5 0 R",
                    "selected" => "<< /On 5 0 R /Off false >>",
                    "single" => "<< /Off 5 0 R >>",
                    "ambiguous" => "<< /On true /Other 5 0 R >>",
                    "empty" => "<< >>",
                    _ => "false",
                };
                using var doc = StructureDocuments.Open(
                    string.Empty,
                    $"<< /AP << /N {normal} {(extras ? "/R 5 0 R" : string.Empty)} >> {(state ? "/AS /On" : string.Empty)} /Parent 6 0 R >>",
                    MiniPdf.Stream("/Subtype /Form", "q Q"),
                    button ? "<< /FT /Btn >>" : "<< /FT /Tx >>");
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
                var original = StructureDocuments.Dictionary(doc, AnnotationNumber);
                var copy = original.Clone();
                var tally = new PdfAConversionAnnotationTally();
                PdfAConversionAppearances.Fix(session, original, copy, button || state ? Widget : "Text", false, tally);
                var kept = copy.GetDictionary(KnownName.AP)!;
                if (kept.Count != 1 || tally.ExtraAppearances != (extras ? 1 : 0))
                {
                    return false;
                }

                if (button)
                {
                    var states = kept.GetDictionary(KnownName.N);
                    return tally.MissingAppearances == (kind is "empty" or "invalid" ? 1 : 0)
                        && (kind != StreamKind || states!.GetStream(copy.GetName(KnownName.AS)) is not null);
                }

                var usable = kind is StreamKind or "single" || (kind == "selected" && state);
                return (kept.GetStream(KnownName.N) is not null) == usable && tally.MissingAppearances == (usable ? 0 : 1);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Absent normal appearances are permitted only for the specified types and zero-size annotations at the target level.</summary>
    [Test]
    public void MissingNormalAppearanceIsEditionSpecific() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfALevel>())),
            Gen.Const(shape.Pick("Projection", "Popup", "Link", Widget, "Square")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (level, type, zero, rollover) =>
            {
                using var doc = StructureDocuments.Open(string.Empty, rollover ? "<< /AP << /R true >> >>" : "<< >>");
                var original = StructureDocuments.Dictionary(doc, AnnotationNumber);
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, level, [], budget.Token);
                var copy = original.Clone();
                var tally = new PdfAConversionAnnotationTally();
                PdfAConversionAppearances.Fix(session, original, copy, type, zero, tally);
                var needed = session.Part == PdfAClaim.Part1 ? type == Widget : !zero && type is not ("Popup" or "Link") && (type != "Projection" || session.Part != PdfAClaim.Part4);
                return !copy.ContainsKey(KnownName.AP) && tally.MissingAppearances == (needed ? 1 : 0) && tally.ExtraAppearances == (rollover ? 1 : 0);
            },
            iter: FuzzInputs.CombinedCases);
}
