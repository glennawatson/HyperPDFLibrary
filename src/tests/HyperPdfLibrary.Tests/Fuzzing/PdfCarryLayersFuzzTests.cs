// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks copied layer lists, states and radio groups against the objects actually copied.</summary>
public sealed class PdfCarryLayersFuzzTests
{
    /// <summary>The first source layer.</summary>
    private const int First = 4;

    /// <summary>The most layers in a generated source.</summary>
    private const int Layers = 3;

    /// <summary>The number of copies tried.</summary>
    private const int Samples = 600;

    /// <summary>Copied layers join the target's list, and start hidden only where a source configuration hid them.</summary>
    /// <param name="cancellationToken">Cancels copying.</param>
    [Test]
    public void CopiedLayersJoinTheListWithOrWithoutASourceConfiguration(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, Layers], Gen.Int[1, Layers], Gen.Bool, Gen.UInt).Sample(
            (count, copied, configured, hidden) =>
            {
                var references = string.Join(' ', Enumerable.Range(First, count).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
                var off = string.Join(
                    ' ',
                    Enumerable.Range(0, count).Where(i => (hidden & (1U << i)) != 0).Select(static i => string.Create(CultureInfo.InvariantCulture, $"{First + i} 0 R")));
                var configuration = configured ? $" /D << /OFF [{off}] >>" : string.Empty;
                using var source = StructureDocuments.Open(
                    $"/OCProperties << /OCGs [{references}]{configuration} >>",
                    [.. Enumerable.Repeat("<< /Type /OCG /Name (A) >>", count)]);
                using var target = StructureDocuments.Open(string.Empty);
                using var edit = PdfDocumentEditing.BeginEdit(target, "Import layers");
                var importer = new PdfStoreImporter(edit, target.Objects, source.Objects, cancellationToken);
                var imported = Enumerable.Range(0, Math.Min(copied, count)).Select(i => importer.Import(PdfValue.FromReference(new(First + i, 0)))).ToArray();
                var context = new PdfCarryContext(importer);
                new PdfCarryLayers(context).Finish();
                context.Flush();
                edit.Commit();
                var set = PdfDocumentLayers.GetOptionalContent(target);
                return set.Layers.Count == imported.Length
                    && imported.Select(value => set.IsVisible(value)).SequenceEqual(imported.Select((_, i) => !configured || (hidden & (1U << i)) == 0));
            },
            iter: Samples);

    /// <summary>Removing source groups from a copy trims their references without changing the target's existing layers.</summary>
    [Test]
    public void ConfigurationNamesOnlyCopiedGroups() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (both, existing, enabled) =>
        {
            const string layers = "/OCProperties << /OCGs [4 0 R 5 0 R 6 0 R] /D << /OFF [4 0 R] /RBGroups [false [6 0 R] [4 0 R 5 0 R 6 0 R null]]"
                + " /AS [false << >> << /Event /Print /OCGs [6 0 R] >> << /Event /View /Category [/View] /OCGs [4 0 R 5 0 R null 6 0 R] >>] >> >>";
            using var source = StructureDocuments.Open(layers, "<< /Type /OCG /Name (A) >>", "<< /Type /OCG /Name (B) >>", "<< /Type /OCG /Name (C) >>");
            using var target = StructureDocuments.Open(
                existing ? "/OCProperties 4 0 R" : string.Empty,
                $"<< /OCGs [5 0 R] /D << /BaseState /{(enabled ? "ON" : "OFF")} /Order [5 0 R] /RBGroups [] /AS [] >> >>",
                "<< /Type /OCG /Name (Original) >>");
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Import layer configuration");
            var importer = new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token);
            var first = importer.Import(PdfValue.FromReference(new(First, 0))).AsReference();
            var second = both ? importer.Import(PdfValue.FromReference(new(First + 1, 0))).AsReference() : default;
            var context = new PdfCarryContext(importer);
            new PdfCarryLayers(context).Finish();
            context.Flush();
            edit.Commit();
            var set = PdfDocumentLayers.GetOptionalContent(target);
            var config = target.Catalog.GetDictionary(KnownName.OCProperties)!.GetDictionary(KnownName.D)!;
            var states = config.GetArray(KnownName.AS)!;
            var members = states.GetDictionary(0)!.GetArray(KnownName.OCGs)!;
            var radio = config.GetArray(KnownName.RBGroups);
            return states.Count == 1 && members.Count == (both ? 1 + 1 : 1) && members.GetRaw(0).AsReference() == first
                && !set.IsVisible(PdfValue.FromReference(first)) && (!both || (set.IsVisible(PdfValue.FromReference(second)) && members.GetRaw(1).AsReference() == second))
                && (both ? radio!.GetArray(0)!.Items.SequenceEqual(members.Items) : (radio?.Count ?? 0) == 0)
                && set.Layers.Count == members.Count + (existing ? 1 : 0)
                && (!existing || config.GetArray(KnownName.Order)!.Count == set.Layers.Count);
        });
}
