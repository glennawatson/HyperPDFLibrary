// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks spot colour definitions and DeviceN limits independently of page rendering.</summary>
public sealed class PdfASeparationChecksFuzzTests
{
    /// <summary>The colourant listed in the Colorants dictionary.</summary>
    private const string Spot = "/Spot";

    /// <summary>The private name listed in the Process dictionary.</summary>
    private const string Other = "/Other";

    /// <summary>Spots with the same name need equivalent alternates and tints. An inconsistent name remains inconsistent on later use.</summary>
    [Test]
    public void RepeatedSpotsKeepTheirOriginalDefinition() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Spot, Other, "null")),
            Gen.Const(shape.Pick("/DeviceGray", "/DeviceRGB", "null")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (name, alternate, changeTint, empty) =>
            {
                var original = empty ? "null" : "/DeviceGray";
                var spot = $"[/Separation {name} {alternate} {(changeTint ? "1" : "0")}]";
                using var doc = StructureDocuments.Open(string.Empty, $"[/Separation /Spot {original} 0]", spot, spot);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                const int first = 4;
                const int definitions = 3;
                for (var index = first; index < first + definitions; index++)
                {
                    var space = PdfAColourSpaceParsing.Parse(state, PdfValue.FromReference(new(index, 0)), null, false)!.Value;
                    PdfASeparationChecks.VisitSeparation(state, space);
                    PdfASeparationChecks.VisitSeparation(state, space);
                }

                var inconsistent = name == Spot && (original != alternate || changeTint);
                return (state.Context.FailureOf(PdfARule.SeparationConsistent)?.Count ?? 0) == (inconsistent ? definitions - 1 : 0);
            });

    /// <summary>Only spot names require a definition, in either Colorants or Process. PDF/A-4 has no component count limit.</summary>
    [Test]
    public void DeviceNChecksDefinitionsAndTheEditionLimit() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(PdfALevel.PdfA1B, PdfALevel.PdfA2B, PdfALevel.PdfA4)),
            Gen.Const(shape.Pick("null", "/None", "/Cyan", Spot, Other, "true")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(static (level, name, spot, process, count) =>
        {
            const int firstLimit = 8;
            const int laterLimit = 32;
            var total = count % (laterLimit + laterLimit);
            var names = name == "null" ? "null" : $"[{string.Join(' ', Enumerable.Repeat(name, total))}]";
            var colours = spot ? "/Colorants << /Spot [/Separation /Spot /DeviceGray 0] /Aux /DeviceGray /Bad true >>" : string.Empty;
            var processSpace = process ? "/Process << /ColorSpace /DeviceCMYK /Components [/Cyan /Other] >>" : string.Empty;
            var attributes = spot || process ? $"<< {colours} {processSpace} >>" : "null";
            using var doc = StructureDocuments.Open(string.Empty, $"[/DeviceN {names} /DeviceCMYK 0 {attributes}]");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, level, budget.Token));
            const int first = 4;
            var space = PdfAColourSpaceParsing.Parse(state, PdfValue.FromReference(new(first, 0)), null, false)!.Value;
            PdfASeparationChecks.VisitDeviceN(state, space);
            PdfASeparationChecks.VisitDeviceN(state, space);
            var size = name == "null" ? 0 : total;
            var defined = size == 0 || name is "/None" or "/Cyan" || (spot && name == Spot) || (process && name == Other);
            return (state.Context.FailureOf(PdfARule.DeviceNComponentsPdfA1) is not null) == (level == PdfALevel.PdfA1B && size > firstLimit)
                && (state.Context.FailureOf(PdfARule.DeviceNComponents) is not null) == (level == PdfALevel.PdfA2B && size > laterLimit)
                && (state.Context.FailureOf(PdfARule.DeviceNColorants) is not null) == (level != PdfALevel.PdfA1B && !defined);
        });
}
