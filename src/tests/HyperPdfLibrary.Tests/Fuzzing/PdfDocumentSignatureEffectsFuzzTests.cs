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

/// <summary>Checks advisory signature reports against field locks, certification levels and pending edits.</summary>
public sealed class PdfDocumentSignatureEffectsFuzzTests
{
    /// <summary>The field value object changed in the lock property.</summary>
    private const int TextField = 6;

    /// <summary>The highest certification permission level.</summary>
    private const int AnnotationLevel = 3;

    /// <summary>The fully qualified name of the changed text field.</summary>
    private const string ChangedName = "group.text";

    /// <summary>Field locks match full name components rather than a common string prefix.</summary>
    [Test]
    public void LocksApplyOnlyToTheirNamedFields() =>
        Gen.Select(Gen.OneOf("Include", "All", "Exclude", "Unknown"), Gen.OneOf("group", ChangedName, "grou", "group.text.more"), Gen.Int[1, AnnotationLevel], Gen.Bool)
            .Sample(static (action, listed, permission, incremental) =>
            {
                var rule = $"<< /Action /{action} /Fields [({listed})] >>";
                var cert = string.Create(CultureInfo.InvariantCulture, $"<< /TransformMethod /DocMDP /TransformParams << /P {permission} >> >>");
                using var doc = StructureDocuments.Open(
                    "/AcroForm << /Fields [null 4 0 R 4 0 R << /FT /Sig /T (blank) >>] >> /Perms << /DocMDP 7 0 R >>",
                    "<< /T (group) /Kids [5 0 R 6 0 R 4 0 R] >>",
                    "<< /Parent 4 0 R /FT /Sig /T (cert) /V 7 0 R /Lock << >> /Kids [null << /Subtype /Widget >>] >>",
                    "<< /Parent 4 0 R /FT /Tx /T (text) /V (old) >>",
                    $"<< /Type /Sig /Contents <00> /Reference [null {cert} << /TransformMethod /FieldMDP >> << /TransformMethod /FieldMDP /TransformParams {rule} >>] >>");
                var field = StructureDocuments.Dictionary(doc, TextField).Clone();
                field.Set(KnownName.V, PdfValue.FromInteger(permission));
                StoreEditing.Replace(doc.Objects, new(TextField, 0), PdfValue.FromDictionary(field));
                var report = PdfDocumentSignatureEffects.GetSignatureEffects(doc, incremental);
                var signed = report.Signatures.Single(static s => s.IsSigned);
                var matches = listed is "group" or ChangedName;
                var locked = action == "All" || (action == "Include" && matches) || (action == "Exclude" && !matches);
                return report.Kinds == PdfChangeKinds.FormFill && report.ChangedFields is [ChangedName]
                    && signed.FieldName == "group.cert" && signed.Permission == permission && signed.IsCertification && signed.KeepsSignedBytes == incremental
                    && signed.LockedFieldsChanged.SequenceEqual(locked ? [ChangedName] : Array.Empty<string>())
                    && signed.DisallowedKinds == (permission == 1 ? PdfChangeKinds.FormFill : PdfChangeKinds.None)
                    && signed.RemainsValid == (incremental && permission != 1 && !locked) && !report.Signatures.Single(static s => !s.IsSigned).RemainsValid;
            });

    /// <summary>A change to the signature object itself is distinguished from a change to another key of its field.</summary>
    [Test]
    public void SignatureValueChangesInvalidateItsByteClaim() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (rewriteValue, indirect, catalogCert) =>
        {
            const string signature = "<< /Type /Sig /Contents <00> >>";
            var perms = catalogCert ? "/Perms << /DocMDP 5 0 R >>" : string.Empty;
            using var doc = StructureDocuments.Open(
                $"/AcroForm << /Fields [4 0 R] >> {perms}",
                $"<< /T (A) /FT /Sig /V {(indirect ? "5 0 R" : signature)} /Lock << /P 1 /Action /All >> >>",
                signature);
            const int signatureField = 4;
            const int signatureValue = 5;
            var index = indirect && rewriteValue ? signatureValue : signatureField;
            var edited = StructureDocuments.Dictionary(doc, index).Clone();
            if (rewriteValue && !indirect)
            {
                edited.Set(KnownName.V, PdfValue.FromReference(new(signatureValue, 0)));
            }
            else
            {
                edited.Set(KnownName.M, PdfValue.FromString("D:20000101"u8.ToArray()));
            }

            StoreEditing.Replace(doc.Objects, new(index, 0), PdfValue.FromDictionary(edited));
            var effect = PdfDocumentSignatureEffects.GetSignatureEffects(doc, true).Signatures.Single();
            return effect.IsSigned && effect.Permission == 1 && effect.KeepsSignedBytes != rewriteValue && effect.LockedFieldsChanged.Count == 0;
        });
}
