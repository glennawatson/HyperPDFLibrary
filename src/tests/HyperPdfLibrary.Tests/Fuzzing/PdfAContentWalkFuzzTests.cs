// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the graphics state shared by all readable parts of a split page program.</summary>
public sealed class PdfAContentWalkFuzzTests
{
    /// <summary>The text rendering modes a file may name.</summary>
    private const int RenderModes = 8;

    /// <summary>An unreadable or nonstream part does not reset the paint state. Colourless Type 3 glyphs ignore rendering intents.</summary>
    [Test]
    public void SplitProgramsKeepStateAcrossUnreadableParts() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Range(-1, 1)), Gen.Byte)).Sample(
            static (colour, stroke, named, side, extra) =>
            {
                // A rendering mode below, inside or above the defined ones.
                var mode = side switch
                {
                    < 0 => -1 - extra,
                    0 => extra % RenderModes,
                    _ => RenderModes + extra,
                };
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                var parts = new PdfArray(doc.Objects);
                PdfAContentWalk.WalkPage(state, PdfValue.FromArray(parts), default);
                parts.Add(PdfValue.FromStream(new(new(doc.Objects), Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("n ", FuzzInputs.MaximumTokens + extra))))));
                parts.Add(default);
                parts.Add(PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(extra)));
                var paint = $"{(stroke ? "/Pattern CS" : "/Pattern cs")} {(named ? "/P" : string.Empty)} {(stroke ? "SCN" : "scn")}";
                var program = $"{paint} {(colour ? string.Empty : "0 0 0 0 1 1 d1")} /S sh B sh ri /Unset ri";

                // Neither a fractional nor a name operand is an integer rendering mode. Both fall back to ordinary painting.
                parts.Add(PdfValue.FromStream(new(new(doc.Objects), Encoding.ASCII.GetBytes($"{mode} Tr 1 Tr 0.5 Tr /Other Tr {program}"))));
                PdfAContentWalk.WalkPage(state, PdfValue.FromArray(parts), default);
                return (state.Context.FailureOf(PdfARule.RenderingIntentName) is not null) == colour && state.OperatorsSinceCheck < FuzzInputs.MaximumTokens;
            });
}
