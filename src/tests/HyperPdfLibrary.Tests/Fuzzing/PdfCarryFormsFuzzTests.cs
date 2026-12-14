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

/// <summary>Checks field trees rebuilt for copied widgets, including form defaults and calculation order.</summary>
public sealed class PdfCarryFormsFuzzTests
{
    /// <summary>Append-only flag on the target form.</summary>
    private const int AppendOnly = 2;

    /// <summary>Both defined signature flags on the source form.</summary>
    private const int BothFlags = 3;

    /// <summary>The first widget below the intermediate field.</summary>
    private const int Widget = 6;

    /// <summary>The number of generated forms.</summary>
    private const int Samples = 5000;

    /// <summary>The object number of the first field.</summary>
    private const int Field = 4;

    /// <summary>The object number of the last source widget.</summary>
    private const int LastWidget = 10;

    /// <summary>The most widgets copied at once.</summary>
    private const int MostWidgets = 3;

    /// <summary>The source forms, from none to one whose calculation order names no carried field.</summary>
    private static readonly string[] SourceForms =
    [
        string.Empty,
        "/AcroForm << /Fields [4 0 R] >>",
        "/AcroForm << /Fields [4 0 R] /CO [9 0 R] /SigFlags 3 /DR << >> >>",
        "/AcroForm << /Fields [4 0 R] /DR << /Font << /A 7 /B << /Subtype /Type1 >> /C << >> >> >> >>",
        "/AcroForm << /Fields [4 0 R] /DA (/A Tf /A 1 w /B 2 Tf /Z 3 Tf /A) /DR << /Font << /A << >> /A_1 << >> /B << >> >> >> >>",
    ];

    /// <summary>The target forms, from none to one without a field list.</summary>
    private static readonly string[] TargetForms =
    [
        string.Empty,
        "/AcroForm << >>",
        "/AcroForm << /CO [] /Fields [] /XFA (old) >>",
        "/AcroForm << /Fields [<< /T (Own) >>] >>",
        "/AcroForm << /Fields [] /DR << /Font << /A << /Subtype /Type1 >> /B 7 >> >> >>",
    ];

    /// <summary>Any mix of root widgets and nested widgets leaves the target with a readable form.</summary>
    [Test]
    public void AnyWidgetsJoinTheTargetForm() =>
        Gen.Select(Gen.Int[0, SourceForms.Length - 1], Gen.Int[0, TargetForms.Length - 1], Gen.Int[Widget, LastWidget].Array[0, MostWidgets]).Sample(
            static (sourceForm, targetForm, widgets) =>
            {
                using var source = StructureDocuments.Open(
                    SourceForms[sourceForm],
                    "<< /T (Unsigned) /Kids [5 0 R] >>",
                    "<< /T (Branch) /Parent 4 0 R /Kids [6 0 R] >>",
                    "<< /Subtype /Widget /Parent 5 0 R >>",
                    "<< /Subtype /Widget /T (Own) >>",
                    "<< /Subtype /Widget /FT /Sig >>",
                    "<< /Subtype /Widget >>",
                    "<< /Subtype /Widget /Parent 99 0 R >>");
                using var target = StructureDocuments.Open(TargetForms[targetForm]);
                using var edit = PdfDocumentEditing.BeginEdit(target, "Import widgets");
                var importer = new PdfStoreImporter(edit, target.Objects, source.Objects, CancellationToken.None);
                var context = new PdfCarryContext(importer);
                var fields = new PdfCarryForms(context);
                foreach (var number in widgets.Distinct())
                {
                    var prepared = fields.Prepare(StructureDocuments.Dictionary(source, number), number);
                    context.Sink.Override(number, prepared.Dictionary, prepared.KeepParent);
                    _ = importer.Import(PdfValue.FromReference(new(number, 0)));
                }

                fields.Finish(null);
                context.Flush();
                edit.Commit();
                return !fields.HasFields || target.Catalog.GetDictionary(KnownName.AcroForm)?.GetArray(KnownName.Fields) is not null;
            },
            iter: Samples);

    /// <summary>A widget copied within one document keeps the fonts it already shares with the form.</summary>
    [Test]
    public void AWidgetCopiedWithinADocumentKeepsItsFonts() =>
        Gen.Select(Gen.Char['A', 'Z'].Array[1, MostWidgets], Gen.Int[1, LastWidget], Gen.Bool).Sample(
            static (letters, size, listed) =>
            {
                var font = new string(letters);
                var appearance = string.Create(CultureInfo.InvariantCulture, $"/{font} {size} Tf");
                var fonts = listed ? $"/{font} 5 0 R" : "/B << /Subtype /Type1 >>";
                using var document = StructureDocuments.Open(
                    $"/AcroForm << /Fields [4 0 R] /DR << /Font << {fonts} >> >> >>",
                    $"<< /Subtype /Widget /T (Own) /DA ({appearance}) >>",
                    "<< /Subtype /Type1 >>");
                using var edit = PdfDocumentEditing.BeginEdit(document, "Copy widget");
                var importer = new PdfStoreImporter(edit, document.Objects, document.Objects, CancellationToken.None);
                var fields = new PdfCarryForms(new(importer));
                return fields.Prepare(StructureDocuments.Dictionary(document, Field), Field).Dictionary.Text("DA") == appearance;
            },
            iter: Samples);

    /// <summary>A partial copy keeps field inheritance, appends only carried calculations and preserves old field names.</summary>
    [Test]
    public void NestedWidgetsShareOneRenumberedField() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (existing, both, signature, reporting) =>
        {
            const string form = "/AcroForm << /Fields [4 0 R] /CO [null 4 0 R 6 0 R 7 0 R 3 0 R] /SigFlags 3 /NeedAppearances true "
                + "/DA (/F 12 Tf) /Q 1 /DR << /ProcSet [/Text] /Extra 1 /Font << /F << /Subtype /Type1 /BaseFont /Helvetica >> /Absent null >> >> >>";
            const string destination = "/AcroForm << /Fields [<< /T (Account) >> null << >>] /SigFlags 2 /XFA (outdated) /CO [3 0 R] "
                + "/DR << /ProcSet [/PDF] /Font << /F << /Subtype /Type1 /BaseFont /Courier >> >> >> >>";
            using var source = StructureDocuments.Open(
                form,
                $"<< /T (Account) /FT /{(signature ? "Sig" : "Tx")} /Ignored null /Kids [5 0 R] >>",
                "<< /T (Branch) /Parent 4 0 R /Kids [6 0 R 7 0 R] >>",
                "<< /Subtype /Widget /Parent 5 0 R /DA (/F 7 Tf) >>",
                "<< /Subtype /Widget /Parent 5 0 R >>");
            using var target = StructureDocuments.Open(existing ? destination : string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Import nested fields");
            var importer = new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token);
            var context = new PdfCarryContext(importer);
            var fields = new PdfCarryForms(context);
            var first = Copy(Widget);
            var second = both ? Copy(Widget + 1) : default;
            var report = reporting ? new PdfPageEditReport() : null;
            fields.Finish(report);
            context.Flush();
            edit.Commit();
            var result = target.Catalog.GetDictionary(KnownName.AcroForm)!;
            var roots = result.GetArray(KnownName.Fields)!;
            var root = roots.GetDictionary(roots.Count - 1)!;
            var intermediate = root.GetArray(KnownName.Kids)!.GetDictionary(0)!;
            var kids = intermediate.GetArray(KnownName.Kids)!;
            var calculations = result.GetArray(KnownName.CO)!;
            var resources = result.GetDictionary(KnownName.DR)!;
            var expectedFlags = existing ? AppendOnly : 0;
            if (signature)
            {
                expectedFlags = BothFlags;
            }

            return root.Text("T") == (existing ? "Account_1" : "Account") && !root.Has("Ignored") && intermediate.Text("T") == "Branch"
                && kids.Count == (both ? 1 + 1 : 1) && kids.GetRaw(0).AsReference() == first && (!both || kids.GetRaw(1).AsReference() == second)
                && kids.GetDictionary(0)!.Text("DA") == (existing ? "/F_1 7 Tf" : "/F 7 Tf")
                && (existing ? root : result).Text("DA") == (existing ? "/F_1 12 Tf" : "/F 12 Tf") && (existing ? root : result).GetInt32(KnownName.Q) == 1
                && result.GetBoolean(KnownName.NeedAppearances) && result.GetInt32(KnownName.SigFlags) == expectedFlags
                && !result.ContainsKey(KnownName.XFA) && (report is null || report.FormChanges.Count == (existing ? 1 : 0))
                && calculations.Count == kids.Count + 1 + (existing ? 1 : 0) && calculations.GetRaw(calculations.Count - 1).AsReference() == (both ? second : first)
                && resources.GetInt32(target.Objects.Names.Intern("Extra")) == 1 && !resources.GetDictionary(KnownName.Font)!.Has("Absent");

            PdfObjectId Copy(int number)
            {
                var prepared = fields.Prepare(StructureDocuments.Dictionary(source, number), number);
                context.Sink.Override(number, prepared.Dictionary, prepared.KeepParent);
                return importer.Import(PdfValue.FromReference(new(number, 0))).AsReference();
            }
        });
}
