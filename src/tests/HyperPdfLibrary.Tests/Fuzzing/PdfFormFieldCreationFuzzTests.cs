// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field and widget identity through creation, editing, moving and removal.</summary>
public sealed class PdfFormFieldCreationFuzzTests
{
    /// <summary>The number of generated layouts.</summary>
    private const int Samples = 24;

    /// <summary>The sibling fields share a parent but may use different pages.</summary>
    private const int Pages = 2;

    /// <summary>Empty batches do nothing, and even a failure late in a batch leaves the document unchanged.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task BatchValidationIsAtomic() =>
        Gen.Bool.SampleAsync(static async missingWidget =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var budget = FuzzInputs.Budget();
            var token = budget.Token;
            var valid = FormDesignDocuments.Text("valid", 0);
            var invalid = valid with { Name = "invalid", Widgets = missingWidget ? [null!] : [FormDesignDocuments.Place(-1, 0)] };
            await Assert.That(await PdfFormFieldCreation.CreateFieldsAsync(doc, [], token)).IsEmpty();
            await Assert.That(async () => await PdfFormFieldCreation.CreateFieldsAsync(doc, [valid, null!], token)).Throws<ArgumentNullException>();
            if (missingWidget)
            {
                await Assert.That(async () => await PdfFormFieldCreation.CreateFieldsAsync(doc, [valid, invalid], token)).Throws<ArgumentNullException>();
            }
            else
            {
                await Assert.That(async () => await PdfFormFieldCreation.CreateFieldsAsync(doc, [valid, invalid], token)).Throws<ArgumentOutOfRangeException>();
            }

            await Assert.That(await PdfFormFieldEditing.GetFieldsAsync(doc, token)).IsEmpty();
        });

    /// <summary>Editing or moving a field leaves its sibling alone, and the new name and value survive a compact save.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task TextFieldEditsSurviveSavingAndRenaming() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (suffix, multiple, batch, asynchronous) =>
            {
                using var budget = FuzzInputs.Budget();
                using var document = FormDesignDocuments.OpenPlain(Pages);
                var token = budget.Token;
                var name = string.Create(CultureInfo.InvariantCulture, $"Parent.Text{suffix}");
                var content = string.Create(CultureInfo.InvariantCulture, $"Draft {suffix}");
                var field = FormDesignDocuments.Text(name, 0) with { Tooltip = content, DefaultValue = "prior", Value = content };
                if (multiple)
                {
                    field = field with { Widgets = [FormDesignDocuments.Place(0, 0), FormDesignDocuments.Place(1, 0)] };
                }

                var sibling = FormDesignDocuments.Text("Parent.Sibling", 1) with { Value = "untouched", GenerateAppearances = false };
                if (batch)
                {
                    var group = asynchronous ? await PdfFormFieldCreation.CreateFieldsAsync(document, [field, sibling], token) : PdfFormFieldCreation.CreateFields(document, [field, sibling]);
                    await Assert.That(group.Select(static created => created.Name).SequenceEqual([name, sibling.Name])).IsTrue();
                }
                else
                {
                    var first = asynchronous ? await PdfFormFieldCreation.CreateFieldAsync(document, field, token) : PdfFormFieldCreation.CreateField(document, field);
                    await Assert.That(first.FieldId.IsValid).IsTrue();
                    _ = await PdfFormFieldCreation.CreateFieldAsync(document, sibling, token);
                }

                var details = PdfFormFieldEditing.GetField(document, name, token)!;
                await Assert.That(details.Widgets.Length).IsEqualTo(multiple ? Pages : 1);
                await Assert.That(details.Tooltip).IsEqualTo(content);
                await Assert.That(details.Value).IsEqualTo(content);
                var changes = new PdfFieldChanges { Value = "final", DefaultValue = content, Quadding = 1, AddFlags = PdfFieldFlags.Required, BorderColor = PdfFieldColor.Black };
                var result = asynchronous ? await PdfFormFieldEditing.ChangeFieldAsync(document, name, changes, token) : PdfFormFieldEditing.ChangeField(document, name, changes);
                await Assert.That(result.ThrowIfRefused().Applied).IsTrue();
                const string destination = "Moved.Renamed";
                var rename = asynchronous ? await PdfFormFieldRenaming.RenameFieldAsync(document, name, destination, token) : PdfFormFieldRenaming.RenameField(document, name, destination);
                await Assert.That(rename.Renamed).IsTrue();
                using var reopened = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(document), null);
                await Assert.That((await PdfFormFieldEditing.GetFieldsAsync(reopened, token)).Length).IsEqualTo(Pages);
                await Assert.That(PdfFormFieldEditing.GetField(reopened, destination)!.Value).IsEqualTo("final");
                await Assert.That(PdfFormFieldEditing.GetField(reopened, name)).IsNull();
                var removed = asynchronous ? await PdfFormFieldRemoval.RemoveFieldAsync(reopened, destination, token) : PdfFormFieldRemoval.RemoveField(reopened, destination);
                await Assert.That(removed.WidgetCount).IsEqualTo(details.Widgets.Length);
                await Assert.That(PdfFormFieldEditing.GetFields(reopened).Single().Value).IsEqualTo("untouched");
            },
            iter: Samples);
}
