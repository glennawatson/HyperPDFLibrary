// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks changes to tagged content against the public tree read after each edit.</summary>
public sealed class PdfDocumentStructureEditingFuzzTests
{
    /// <summary>The custom role used by a tag.</summary>
    private const string UsedRole = "Custom";

    /// <summary>A role with no tag.</summary>
    private const string SpareRole = "Spare";

    /// <summary>Moves to either end, even when adding the offset to the original index would overflow.</summary>
    /// <returns>The generated edit histories.</returns>
    [Test]
    public Task MovingAndLiftingPreserveTheChildAndItsContent() =>
        Gen.Select(Gen.Bool, Gen.Bool).SampleAsync(static async (useParent, last) =>
        {
            using var budget = FuzzInputs.Budget();
            using var doc = Build("Sect", "P", string.Empty, string.Empty);
            var root = Root(doc);
            var child = root.Kids[1].Element!;
            var id = child.Id;
            await Assert.That(await PdfDocumentStructureEditing.MoveAsync(doc, child, int.MaxValue, budget.Token)).IsFalse();
            await Assert.That(await PdfDocumentStructureEditing.MoveAsync(doc, child, int.MinValue, budget.Token)).IsTrue();
            await Assert.That(Root(doc).Kids[0].Element!.Id).IsEqualTo(id);
            await Assert.That(await PdfDocumentStructureEditing.MoveAsync(doc, Root(doc).Kids[0].Element!, int.MaxValue, budget.Token)).IsTrue();
            root = Root(doc);
            if (useParent)
            {
                await PdfDocumentStructureEditing.MoveIntoAsync(doc, root.Kids[1].Element!, root.Kids[0].Element!, budget.Token);
            }
            else
            {
                await PdfDocumentStructureEditing.NestAsync(doc, root.Kids[1].Element!, budget.Token);
            }

            var group = Root(doc).Kids.Single().Element!;
            var nested = group.Kids.Single().Element!;
            await Assert.That(nested.Id).IsEqualTo(id);
            await Assert.That(() => PdfDocumentStructureEditing.MoveInto(doc, group, nested)).Throws<InvalidOperationException>();
            if (last)
            {
                await PdfDocumentStructureEditing.UnnestAsync(doc, nested, budget.Token);
                await Assert.That(Root(doc).Kids[1].Element!.Id).IsEqualTo(id);
                await PdfDocumentStructureEditing.RemoveAsync(doc, Root(doc).Kids[0].Element!, budget.Token);
            }
            else
            {
                await PdfDocumentStructureEditing.RemoveAsync(doc, group, budget.Token);
            }

            var lifted = Root(doc).Kids.Single().Element!;
            await Assert.That(lifted.Id).IsEqualTo(id);
            await Assert.That(lifted.Parent!.Id).IsEqualTo(root.Id);
            await Assert.That(() => PdfDocumentStructureEditing.Remove(doc, lifted)).Throws<InvalidOperationException>();
        });

    /// <summary>Text changes survive changing the tag's type. Clearing a text field restores the absent value.</summary>
    /// <returns>The generated text and tag edits.</returns>
    [Test]
    public Task TypeAndTextEditsLeaveUnrelatedEntriesAlone() =>
        Gen.Select(Gen.Enum<PdfStructureTextField>(), Gen.OneOf("en-AU", "de", "fr-CA"), Gen.OneOf("H2", "Quote", "P")).SampleAsync(static async (field, value, type) =>
        {
            using var doc = Build("Sect", "P", string.Empty, string.Empty);
            using var budget = FuzzInputs.Budget();
            var child = Root(doc).Kids[1].Element!;
            await Assert.That(PdfDocumentStructureEditing.GetTypeChoices(doc, child)).Contains(type);
            await PdfDocumentStructureEditing.SetTypeAsync(doc, child, type, budget.Token);
            await PdfDocumentStructureEditing.SetTextAsync(doc, child, field, value, budget.Token);
            var changed = Root(doc).Kids[1].Element!;
            await Assert.That(changed.RawType).IsEqualTo(type);
            await Assert.That(Read(changed, field)).IsEqualTo(value);
            await PdfDocumentStructureEditing.SetTextAsync(doc, child, field, string.Empty, budget.Token);
            await Assert.That(Read(Root(doc).Kids[1].Element!, field)).IsNull();
            await Assert.That(() => PdfDocumentStructureEditing.SetText(doc, child, PdfStructureTextField.Language, "Not a language")).Throws<ArgumentException>();
            await Assert.That(() => PdfDocumentStructureEditing.SetType(doc, child, "NoSuchType")).Throws<ArgumentException>();
        });

    /// <summary>Independent attribute owners keep their own entries regardless of how the original attributes were stored.</summary>
    /// <returns>The generated attribute edits.</returns>
    [Test]
    public Task LayoutTableAndListAttributesDoNotOverwriteEachOther() =>
        Gen.Select(Gen.Enum<PdfTableScope>(), Gen.Byte, Gen.OneOf(string.Empty, "/A << /O /Layout /Placement /Block >>", "/A [0 << /O /Table /Scope /Row >>]"))
        .SampleAsync(static async (scope, size, attributes) =>
        {
            using var doc = Build("L", "TH", attributes, string.Empty);
            using var budget = FuzzInputs.Budget();
            var root = Root(doc);
            var list = root.Kids[0].Element!;
            var header = root.Kids[1].Element!;
            var rows = size + 1;
            PdfDocumentStructureEditing.SetPlacement(doc, header, "End");
            PdfDocumentStructureEditing.SetCellSpans(doc, header, rows, 1);
            await PdfDocumentStructureEditing.SetTableScopeAsync(doc, header, scope, budget.Token);
            PdfDocumentStructureEditing.SetListNumbering(doc, list, "Decimal");
            var read = Root(doc);
            var cell = read.Kids[1].Element!.Attributes;
            await Assert.That(cell.Scope).IsEqualTo(scope);
            await Assert.That(cell.RowSpan).IsEqualTo(rows);
            await Assert.That(cell.Placement).IsEqualTo("End");
            await Assert.That(read.Kids[0].Element!.Attributes.ListNumbering).IsEqualTo("Decimal");
            PdfDocumentStructureEditing.SetListNumbering(doc, list, null);
            PdfDocumentStructureEditing.SetPlacement(doc, header, null);
            await Assert.That(Root(doc).Kids[1].Element!.Attributes.Placement).IsEmpty();
            await Assert.That(Root(doc).Kids[0].Element!.Attributes.ListNumbering).IsEmpty();
        });

    /// <summary>A mapping for an unused name can be removed without disturbing tags or non-name entries.</summary>
    [Test]
    public void UsedRoleMappingsCannotBeRemoved() =>
        Gen.Select(Gen.OneOf("Div", "P", "Figure"), Gen.OneOf(string.Empty, "/RoleMap << /Bad 1 >>")).Sample(static (target, map) =>
        {
            using var doc = Build("Sect", UsedRole, string.Empty, map);
            var initial = PdfDocumentStructureEditing.GetRoleMap(doc);
            PdfDocumentStructureEditing.SetRoleMapping(doc, UsedRole, target);
            PdfDocumentStructureEditing.SetRoleMapping(doc, SpareRole, target);
            _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentStructureEditing.RemoveRoleMapping(doc, UsedRole));
            return initial.Length == 0 && PdfDocumentStructureEditing.RemoveRoleMapping(doc, SpareRole)
                && !PdfDocumentStructureEditing.RemoveRoleMapping(doc, SpareRole)
                && PdfDocumentStructureEditing.GetRoleMap(doc).Single().MapsTo == target
                && Root(doc).Kids[1].Element!.MappedType == target;
        });

    /// <summary>Reads the entry selected by the generator.</summary>
    /// <param name="element">The current tree element.</param>
    /// <param name="field">The entry to read.</param>
    /// <returns>The element text.</returns>
    private static string? Read(PdfStructureElement element, PdfStructureTextField field) => field switch
    {
        PdfStructureTextField.ActualText => element.ActualText,
        PdfStructureTextField.AlternateText => element.AlternateText,
        PdfStructureTextField.Title => element.Title,
        PdfStructureTextField.Language => element.Language,
        _ => element.Expansion,
    };

    /// <summary>Gets the current root element, not an old snapshot from before the edit.</summary>
    /// <param name="document">The edited document.</param>
    /// <returns>The root element.</returns>
    private static PdfStructureElement Root(PdfDocument document) => PdfDocumentTagged.GetStructureTree(document)!.Roots.Single();

    /// <summary>Builds a legacy structure tree with one empty element and one holding page content.</summary>
    /// <param name="first">The empty element type.</param>
    /// <param name="second">The content element type.</param>
    /// <param name="attributes">The content element attributes.</param>
    /// <param name="map">The optional root mapping.</param>
    /// <returns>The opened document.</returns>
    private static PdfDocument Build(string first, string second, string attributes, string map)
    {
        var bytes = MiniPdf.Build(
    [
        "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
        "<< /Type /StructElem /S /Document /P 5 0 R /K [6 0 R 7 0 R] >>",
        $"<< /Type /StructTreeRoot /K 4 0 R {map} >>",
        $"<< /Type /StructElem /S /{first} /P 4 0 R >>",
        $"<< /Type /StructElem /S /{second} /P 4 0 R /Pg 3 0 R /K 0 {attributes} >>",
    ]);
        return PdfDocumentReader.Open(bytes, null);
    }
}
