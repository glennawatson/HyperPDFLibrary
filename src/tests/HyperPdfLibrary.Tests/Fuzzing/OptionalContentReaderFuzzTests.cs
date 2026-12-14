// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the object identity snapshot that lets layer switches survive unrelated PDF edits.</summary>
public sealed class OptionalContentReaderFuzzTests
{
    /// <summary>The first group in a one-page test document.</summary>
    private const int FirstGroup = 4;

    /// <summary>The referenced object that is not a dictionary.</summary>
    private const int MissingGroup = 6;

    /// <summary>The number of generated small catalogs.</summary>
    private const int Samples = 32;

    /// <summary>Unknown usage categories give no recommendation and do not cancel another category's recommendation.</summary>
    [Test]
    public void UnknownCategoriesDoNotOverrideKnownOnes() =>
        Gen.Bool.Sample(static on =>
        {
            using var document = StructureDocuments.Open(
                "/OCProperties << /OCGs [4 0 R] /D << /AS [null << /Event /Unsupported >> << /OCGs [4 0 R] /Category [/Unknown /View /Print] >>] >> >>",
                $"<< /Type /OCG /Intent [/Design /All] /Usage << /View << /ViewState /{(on ? "ON" : "OFF")} >> /Print <<>> >> >>");
            return new OptionalContentReader().Read(document.Objects).Layers.Single().IsVisible == on;
        });

    /// <summary>Only listed groups get an automatic state, and an absent or empty category selects the event's own category.</summary>
    [Test]
    public void UsesEventCategoryOnlyForTargetedGroups() =>
        Gen.Bool.Sample(static on =>
        {
            const string entries = "/AS [<<>> << /OCGs [] >> << /OCGs [5 0 R] /Category [/Zoom /Print] >> << /OCGs [4 0 R] >> "
                + "<< /OCGs [4 0 R] /Category [/Print] >> << /OCGs [4 0 R] /Category [] >>]";
            using var document = StructureDocuments.Open(
                $"/OCProperties << /OCGs [4 0 R] /D << {entries} >> >>",
                $"<< /Type /OCG /Usage << /View << /ViewState /{(on ? "ON" : "OFF")} >> /Zoom << /min 1 >> >> >>");
            var layer = new OptionalContentReader().Read(document.Objects).Layers.Single();
            return layer.IsVisible == on && !layer.HasZoomLimit;
        });

    /// <summary>In the absence of a group list, references in the configuration are deduplicated in document order.</summary>
    [Test]
    public void ReconstructsMissingGroupList() =>
        Gen.Bool.Sample(static inherited =>
        {
            using var document = StructureDocuments.Open(
                "/OCProperties << /Configs [null] /D << /ON [null 4 0 R 4 0 R 5 0 R] /OFF [5 0 R 6 0 R] /RBGroups [false [5 0 R 4 0 R]] >> >>",
                $"<< /Type /OCG /Intent {(inherited ? "/View" : "/Design")} >>",
                "<< /Type /OCG /Usage << /View << /ViewState /ON >> >> >>",
                "null");
            var set = new OptionalContentReader().Read(document.Objects);
            return set.Layers.Select(static layer => layer.Id).SequenceEqual([FirstGroup, FirstGroup + 1, MissingGroup])
                && !set.IsHiddenByDefault(FirstGroup) && set.IsHiddenByDefault(FirstGroup + 1) && !set.IsHiddenByDefault(int.MaxValue)
                && set.RadioGroups.Single().AsSpan().SequenceEqual([FirstGroup, FirstGroup + 1]) && !set.Configurations[1].AppliesToView;
        });

    /// <summary>Reading a catalog without layer properties clears the previous configuration and produces no layers.</summary>
    [Test]
    public void LargeListsDoNotLeaveStateInAnEmptyRead() =>
        Gen.Byte.Sample(
            static extra =>
            {
                using var document = StructureDocuments.Open("/OCProperties << /OCGs [4 0 R] >>", "<< /Type /OCG >>");
                var store = document.Objects;
                var groups = store.Catalog.GetDictionary(KnownName.OCProperties)!.GetArray(KnownName.OCGs)!;
                var group = groups.GetRaw(0);
                for (var index = 0; index < FuzzInputs.MaximumBytes + extra; index++)
                {
                    groups.Add(group);
                }

                var reader = new OptionalContentReader();
                var set = reader.Read(store);
                _ = store.Catalog.Remove(KnownName.OCProperties);
                var empty = new PdfOptionalContent(store);
                return set.Layers.Single().Id == FirstGroup && reader.Read(store).Layers.Length == 0
                    && empty.IsPrinted(group) && empty.IsExported(group) && empty.IsVisible(group) && !empty.SelectConfiguration(0);
            },
            iter: Samples);

    /// <summary>Replacing any layer object, configuration or container invalidates the snapshot, while restoring it restores the match.</summary>
    [Test]
    public void DetectsReplacedLayerObjects() =>
        Gen.Byte.Sample(
            static value =>
            {
                using var document = StructureDocuments.Open("/OCProperties << /D <<>> /OCGs [<<>> <<>>] /Configs [<<>> <<>>] >>");
                var store = document.Objects;
                var properties = store.Catalog.GetDictionary(KnownName.OCProperties)!;
                var witness = OptionalContentReader.Witness(store);
                foreach (var key in new[] { KnownName.Configs, KnownName.OCGs })
                {
                    var array = properties.GetArray(key)!;
                    var index = value % array.Count;
                    var saved = array.GetRaw(index);
                    array.SetAt(index, PdfValue.FromDictionary(new(store)));
                    if (OptionalContentReader.IsWitnessCurrent(store, witness))
                    {
                        return false;
                    }

                    array.SetAt(index, saved);
                    if (!OptionalContentReader.IsWitnessCurrent(store, witness))
                    {
                        return false;
                    }

                    properties.Set(key, PdfValue.FromArray(array.Clone()));
                    if (OptionalContentReader.IsWitnessCurrent(store, witness))
                    {
                        return false;
                    }

                    properties.Set(key, PdfValue.FromArray(array));
                    array.Add(saved);
                    if (OptionalContentReader.IsWitnessCurrent(store, witness))
                    {
                        return false;
                    }

                    array.RemoveAt(array.Count - 1);
                }

                properties.Set(KnownName.D, PdfValue.FromDictionary(new(store)));
                if (OptionalContentReader.IsWitnessCurrent(store, witness))
                {
                    return false;
                }

                var replacement = new PdfDictionary(store);
                store.Catalog.Set(KnownName.OCProperties, PdfValue.FromDictionary(replacement));
                var empty = OptionalContentReader.Witness(store);
                if (!OptionalContentReader.IsWitnessCurrent(store, empty) || OptionalContentReader.ConfigurationAt(replacement, value) is not null
                    || new OptionalContentReader().Read(store).Layers.Length != 0)
                {
                    return false;
                }

                store.Catalog.Set(KnownName.OCProperties, PdfValue.FromDictionary(new(store)));
                if (OptionalContentReader.IsWitnessCurrent(store, empty))
                {
                    return false;
                }

                _ = store.Catalog.Remove(KnownName.OCProperties);
                return !OptionalContentReader.IsWitnessCurrent(store, empty) && OptionalContentReader.IsWitnessCurrent(store, OptionalContentReader.Witness(store));
            },
            iter: Samples);
}
