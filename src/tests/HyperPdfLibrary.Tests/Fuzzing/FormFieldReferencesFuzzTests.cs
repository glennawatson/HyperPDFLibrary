// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field-name references in catalog and annotation action chains and additional actions.</summary>
public sealed class FormFieldReferencesFuzzTests
{
    /// <summary>The form field being renamed is object four.</summary>
    private const int Field = 4;

    /// <summary>Removing a field drops its name and object references unless doing so would leave an action without any targets.</summary>
    [Test]
    public void RemovedTargetsAreReportedOrTrimmed() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (leaveOne, suffix) =>
        {
            var survivor = $"keep{suffix}";
            var target = leaveOne ? $"({survivor})" : string.Empty;
            using var doc = StructureDocuments.Open(
                $"/AcroForm << /Fields [4 0 R] >> /OpenAction << /S /ResetForm /Fields [4 0 R (old) null {target}] /Next [<< /S /Hide >> << /S /JavaScript /JS (unrelated) >>] >>",
                "<< /FT /Tx /T (old) >>");
            var removed = PdfFormFieldRemoval.RemoveField(doc, "old");
            var remaining = doc.Catalog.GetDictionary(KnownName.OpenAction)!.GetArray(KnownName.Fields)!;
            return removed.Removed is ["old"] && (leaveOne
                ? removed.Unresolved.Length == 0 && remaining.Count == 1 && FieldAttributes.ReadText(remaining.Get(0)) == survivor
                : removed.Unresolved is [var issue] && issue.Description.Contains("no field", StringComparison.Ordinal) && remaining.GetRaw(0).AsReference().Number == Field);
        });

    /// <summary>Indirect text values and direct text values name the same field. Scripts are reported without editing them.</summary>
    [Test]
    public void ActionChainsFollowRenamesRegardlessOfStorage() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (suffix, indirect, single) =>
        {
            var newName = string.Create(CultureInfo.InvariantCulture, $"rename{suffix}");
            var raw = indirect ? "7 0 R" : "(old)";
            var action = $"<< /S /Hide /T {raw} >>";
            var trigger = $"<< /K << /S /ResetForm /Fields [{raw} (unrelated)] >> /F << /S /JavaScript /JS (getField\\('old'\\)) >> >>";
            var next = single ? action : $"[<< /S /Named /N /Print >> {action}]";
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields [4 0 R] >> /OpenAction << /S /Named /Next {next} >>",
                "/Annots [4 0 R 5 0 R]",
                $"<< /FT /Tx /T (old) /Subtype /Widget /Rect [0 0 1 1] /AA {(indirect ? "6 0 R" : trigger)} >>",
                $"<< /Subtype /Link /A {(indirect ? "8 0 R" : action)} >>",
                trigger,
                "(old)",
                action);
            var result = PdfFormFieldRenaming.RenameField(doc, "old", newName);
            var inspected = doc.Catalog.GetDictionary(KnownName.OpenAction)!.Get(KnownName.Next);
            var finalAction = single ? inspected.AsDictionary() : inspected.AsArray()!.GetDictionary(1);
            var additional = StructureDocuments.Dictionary(doc, Field).GetDictionary(KnownName.AA)!;
            var reset = additional.GetDictionary(KnownName.K)!.GetArray(KnownName.Fields)!;
            return result.Renamed && result.UpdatedReferences == 1 + 1 + 1 && result.Unresolved is [var issue]
                && issue.Location.Contains("field", StringComparison.Ordinal) && issue.Description.Contains("'old'", StringComparison.Ordinal)
                && finalAction!.GetText(KnownName.T) == newName && FieldAttributes.ReadText(reset.Get(0)) == newName && FieldAttributes.ReadText(reset.Get(1)) == "unrelated"
                && PdfDocumentEditing.Undo(doc) && PdfFormFieldEditing.GetField(doc, "old") is not null;
        });
}
