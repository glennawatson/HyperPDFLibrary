// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how conversion handles the initial visibility, names and display order of optional content.</summary>
public sealed class PdfAConversionLayersFuzzTests
{
    /// <summary>The second optional content group and last reference missing from the partial order.</summary>
    private const int SecondGroup = 5;

    /// <summary>A layer object.</summary>
    private const string Layer = "<< /Type /OCG >>";

    /// <summary>The object number of the first layer.</summary>
    private const int FirstGroup = 4;

    /// <summary>How far past the nesting limit a group is buried.</summary>
    private const int Buried = 4;

    /// <summary>The third configuration entry is a non-dictionary value.</summary>
    private const int NonDictionaryIndex = 2;

    /// <summary>A group listed deeper than the order is read is listed again at the top.</summary>
    [Test]
    public void GroupsBuriedTooDeeplyAreListedAgain() =>
        Gen.Int[1, PdfLimits.MaxNesting + Buried].Sample(static depth =>
        {
            using var doc = StructureDocuments.Open("/OCProperties << /OCGs [4 0 R] /D << /Name (Default) >> >>", Layer);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var catalog = doc.Catalog.Clone();
            var order = new PdfArray(doc.Objects);
            order.Add(PdfValue.FromReference(new(FirstGroup, 0)));
            for (var i = 1; i < depth; i++)
            {
                var outer = new PdfArray(doc.Objects);
                outer.Add(PdfValue.FromArray(order));
                order = outer;
            }

            var defaults = catalog.GetDictionary(KnownName.OCProperties)!.GetDictionary(KnownName.D)!;
            defaults.Set(KnownName.Order, PdfValue.FromArray(order));
            var changed = PdfAConversionLayers.Apply(session, catalog);
            var written = catalog.GetDictionary(KnownName.OCProperties)!.GetDictionary(KnownName.D)!.GetArray(KnownName.Order)!;
            var buried = depth > PdfLimits.MaxNesting + 1;

            // A lone group at the top is already listed once; one buried past the limit gains a second entry.
            return changed == buried && written.Count == (buried ? 1 + 1 : 1);
        });

    /// <summary>PDF/A-1 cannot remove a hidden layer without changing the page.</summary>
    [Test]
    public void PartOneKeepsHiddenLayersAndRefuses() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(string.Empty, "/OFF []", "/OFF [4 0 R]", "/BaseState /OFF")))).Sample(static (layers, defaults, state) =>
        {
            var entry = defaults ? $"/D << {state} >>" : string.Empty;
            using var doc = StructureDocuments.Open(layers ? $"/OCProperties << {entry} >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA1B, [], budget.Token);
            var catalog = doc.Catalog.Clone();
            var hidden = layers && defaults && state is "/OFF [4 0 R]" or "/BaseState /OFF";
            var changed = PdfAConversionLayers.Apply(session, catalog);
            return changed == (layers && !hidden) && catalog.ContainsKey(KnownName.OCProperties) == hidden && session.HasProblems == hidden
                && session.GetChanges().Length == (changed ? 1 : 0);
        });

    /// <summary>Later parts keep nested orders and choose distinct names even when the fallback is already taken.</summary>
    [Test]
    public void LaterPartsRepairConfigurationsOnlyOnce() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("none", "empty", "partial", "complete", "recursive")))).Sample(static (groups, configs, autoState, order) =>
        {
            var originalOrder = order switch
            {
                "none" => string.Empty,
                "empty" => "/Order []",
                "partial" => "/Order [(set) [4 0 R]]",
                "recursive" => "/Order [6 0 R]",
                _ => "/Order [[4 0 R 5 0 R]]",
            };
            const string configurations = "/Configs [<< /Name (Configuration 2) >> << /Name (Configuration 2) >> true << >>]";
            var entries = $"/D << /Name (Default) {originalOrder} {(autoState ? "/AS []" : string.Empty)} >> {(groups ? "/OCGs [false 4 0 R 5 0 R]" : string.Empty)}";
            using var doc = StructureDocuments.Open($"/OCProperties << {entries} {(configs ? configurations : string.Empty)} >>", Layer, Layer, "[6 0 R]");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var catalog = doc.Catalog.Clone();
            var changed = PdfAConversionLayers.Apply(session, catalog);
            var properties = catalog.GetDictionary(KnownName.OCProperties)!;
            var defaults = properties.GetDictionary(KnownName.D)!;
            var names = properties.GetArray(KnownName.Configs);
            var amended = groups && order is "empty" or "partial" or "recursive";
            var actualOrder = defaults.GetArray(KnownName.Order);
            return changed == (autoState || configs || amended) && !defaults.ContainsKey(session.Store.Names.Intern("AS"u8))
                && (!amended || actualOrder!.GetRaw(actualOrder.Count - 1).AsReference().Number == SecondGroup)
                && (!configs || (names!.GetDictionary(1)!.GetText(KnownName.Name) == "Configuration 2 2" && names.Get(NonDictionaryIndex).AsBoolean()))
                && !PdfAConversionLayers.Apply(session, catalog);
        });
}
