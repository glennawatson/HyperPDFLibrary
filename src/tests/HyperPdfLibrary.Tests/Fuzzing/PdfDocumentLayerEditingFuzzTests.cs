// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks layer names, visibility, grouping and removal through public document edits.</summary>
public sealed class PdfDocumentLayerEditingFuzzTests
{
    /// <summary>The child's name after the edit.</summary>
    private const string Renamed = "Renamed";

    /// <summary>Removing a parent promotes its children, retains their settings and removes its radio group.</summary>
    /// <returns>The layer edits.</returns>
    [Test]
    public Task GroupsSurviveChangingAndRemovingTheirParent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (locked, visible, design) =>
        {
            // /Usage recommends states. The /AS entries apply them on print and export.
            using var document = StructureDocuments.Open(
                "/OCProperties << /OCGs [4 0 R] /D << /AS [<< /Event /Print /Category [/Print] /OCGs [4 0 R] >> << /Event /Export /Category [/Export] /OCGs [4 0 R] >>] >> >>",
                "<< /Type /OCG /Name (Child) >>");
            using var budget = FuzzInputs.Budget();
            var token = budget.Token;
            var a = (await PdfDocumentLayerEditing.AddLayerAsync(document, new("Parent") { IsLocked = locked, IsVisible = visible, Intent = design ? "Design" : "View" }, token)).Number;
            var b = PdfDocumentLayers.GetOptionalContent(document).Layers.Single(static layer => layer.Name == "Child").Id;
            var usage = new PdfLayerUsage { PrintState = visible, ExportState = !visible, Creator = "Tests", CreatorSubtype = "Artwork" };
            await PdfDocumentLayerEditing.SetLayerUsageAsync(document, b, usage, token);
            await PdfDocumentLayerEditing.SetLayerLockedAsync(document, b, !locked, token);
            await PdfDocumentLayerEditing.RenameLayerAsync(document, b, Renamed, token);
            await PdfDocumentLayerEditing.SetLayerOrderAsync(document, [new("Group", 0, [new("Parent", a, [new(Renamed, b, [])])])], token);
            await PdfDocumentLayerEditing.SetRadioGroupsAsync(document, [[a, b]], token);
            await PdfDocumentLayerEditing.SetLayerVisibleAsync(document, b, true, token);
            var child = PdfDocumentLayers.GetOptionalContent(document).Layers.Single(layer => layer.Id == b);
            await Assert.That(child.Name).IsEqualTo(Renamed);
            await Assert.That(child.IsLocked).IsEqualTo(!locked);
            await Assert.That(child.IsPrinted).IsEqualTo(visible);
            await Assert.That(child.IsExported).IsEqualTo(!visible);
            await Assert.That(await PdfDocumentLayerEditing.RemoveLayerAsync(document, a, token)).IsTrue();
            await Assert.That(PdfDocumentLayers.GetOptionalContent(document).Tree.Single().Children.Single().LayerId).IsEqualTo(b);
            PdfDocumentLayerEditing.SetLayerUsage(document, b, null);
            PdfDocumentLayerEditing.SetRadioGroups(document, []);
            await Assert.That(await PdfDocumentLayerEditing.RemoveLayerAsync(document, a, token)).IsFalse();
        });

    /// <summary>A rejected edit leaves the layer names and the order unchanged.</summary>
    [Test]
    public void InvalidSettingsRollBack() =>
        Gen.Bool.Sample(static creator =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var layer = PdfDocumentLayerEditing.AddLayer(document, new("Only")).Number;
            PdfLayerNode node = new("Only", layer, []);
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.SetLayerOrder(document, [node, node]));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.SetLayerOrder(document, [new("Missing", -1, [])]));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.SetRadioGroups(document, [[layer]]));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.SetRadioGroups(document, [[layer, -1]]));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.SetLayerUsage(
                document,
                layer,
                new() { Creator = creator ? "Here" : null, CreatorSubtype = creator ? null : "Artwork" }));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.AddLayer(document, new("Other") { Intent = "Print" }));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentLayerEditing.RenameLayer(document, -1, "Missing"));
            return PdfDocumentLayers.GetOptionalContent(document).Tree.Single().LayerId == layer;
        });
}
