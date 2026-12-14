// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the role of an edited object determines its change category.</summary>
public sealed class PdfChangeClassifierFuzzTests
{
    /// <summary>An object not referenced by the page tree or catalog.</summary>
    private const int Detached = 12;

    /// <summary>An auxiliary dictionary without any identifying entries.</summary>
    private const string EmptyDictionary = "<< >>";

    /// <summary>Catalog, content, annotations, metadata and form flags are recognised through their indirect containers.</summary>
    [Test]
    public void KnownOwnersDetermineChangeKinds() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (remove, extra) =>
        {
            const int form = 4;
            const int fields = 5;
            const int annots = 6;
            const int content = 7;
            const int metadata = 8;
            const int info = 9;
            var bytes = MiniPdf.BuildWithTrailer(
                "/Info 9 0 R",
                "<< /Type /Catalog /Pages 2 0 R /Metadata 8 0 R /AcroForm 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /MediaBox [0 0 10 10] /Annots 6 0 R /Contents [7 0 R null] >>",
                "<< /Fields 5 0 R >>",
                "[]",
                "[]",
                MiniPdf.Stream(string.Empty, "q Q"),
                EmptyDictionary,
                EmptyDictionary);
            using var doc = PdfDocumentReader.Open(bytes, null);
            var classifier = PdfChangeClassifier.Classify(doc);
            var original = StructureDocuments.Dictionary(doc, form);
            var changed = original.Clone();
            changed.Set(extra ? KnownName.Q : KnownName.NeedAppearances, PdfValue.FromBoolean(true));
            var before = PdfValue.FromDictionary(original);
            var after = PdfValue.FromDictionary(changed);
            var catalog = doc.Catalog.Clone();
            catalog.Set(KnownName.DSS, after);
            catalog.Set(KnownName.Version, PdfValue.FromName(KnownName.Name));
            _ = catalog.Remove(KnownName.Metadata);
            _ = catalog.Remove(KnownName.Pages);
            var catalogValue = PdfValue.FromDictionary(catalog);
            var actual = PdfValue.FromDictionary(doc.Catalog);
            var formCatalog = doc.Catalog.Clone();
            formCatalog.Set(KnownName.AcroForm, after);
            var kinds = classifier.ClassifyObject(1, remove ? catalogValue : actual, remove ? actual : catalogValue);
            return kinds == (PdfChangeKinds.Signing | PdfChangeKinds.Metadata | PdfChangeKinds.PageChanges | PdfChangeKinds.Other)
                && classifier.ClassifyObject(1, actual, PdfValue.FromDictionary(formCatalog)) == (extra ? PdfChangeKinds.Other : PdfChangeKinds.FormFill)
                && classifier.ClassifyObject(form, before, after) == (extra ? PdfChangeKinds.Other : PdfChangeKinds.FormFill)
                && classifier.ClassifyObject(fields, before, after) == PdfChangeKinds.Other
                && classifier.ClassifyObject(form, remove ? before : default, remove ? default : after) == PdfChangeKinds.Other
                && classifier.ClassifyObject(annots, before, after) == PdfChangeKinds.Annotations && classifier.ClassifyObject(content, before, after) == PdfChangeKinds.PageChanges
                && classifier.ClassifyObject(metadata, before, after) == PdfChangeKinds.Metadata && classifier.ClassifyObject(info, before, after) == PdfChangeKinds.Metadata
                && classifier.ClassifyObject(1, remove ? actual : default, remove ? default : catalogValue) == PdfChangeKinds.Other;
        });

    /// <summary>An inherited field type determines signing; the changed field name includes the parent but not unnamed ancestors.</summary>
    [Test]
    public void FieldsUseInheritedTypeAndQualifiedNames() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (signing, widget, editValue) =>
        {
            using var doc = StructureDocuments.Open(
                string.Empty,
                $"<< /FT /{(signing ? "Sig" : "Tx")} /T (Parent) /Parent 6 0 R >>",
                $"<< /T (Child) /Parent 4 0 R {(widget ? "/Subtype /Widget" : string.Empty)} >>",
                EmptyDictionary);
            const int child = 5;
            var field = StructureDocuments.Dictionary(doc, child).Clone();
            field.Set(editValue ? KnownName.V : KnownName.AS, PdfValue.FromName(KnownName.Yes));
            StoreEditing.Replace(doc.Objects, new(child, 0), PdfValue.FromDictionary(field));
            var result = PdfChangeClassifier.Classify(doc);
            return result.ChangedObjects.SetEquals([child]) && result.ChangedFields.SequenceEqual(["Parent.Child"])
                && result.Kinds == (signing && editValue ? PdfChangeKinds.Signing : PdfChangeKinds.FormFill);
        });

    /// <summary>Changed dictionary roles, scalars and added auxiliary objects are distinguished from form fill and signature objects.</summary>
    [Test]
    public void ObjectAdditionsAndEditsRespectDictionaryRoles() =>
        Gen.Bool.Sample(static removed =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var classifier = PdfChangeClassifier.Classify(doc);
            var other = new PdfDictionary(doc.Objects);
            var raw = PdfValue.FromDictionary(other);
            bool Classifies(KnownName type, PdfChangeKinds expected)
            {
                var value = new PdfDictionary(doc.Objects);
                value.Set(KnownName.Type, PdfValue.FromName(type));
                var dictionary = PdfValue.FromDictionary(value);
                return classifier.ClassifyObject(Detached, removed ? dictionary : default, removed ? default : dictionary) == expected;
            }

            return Classifies(KnownName.Pages, PdfChangeKinds.PageChanges) && Classifies(KnownName.Page, PdfChangeKinds.PageChanges)
                && Classifies(KnownName.Annot, PdfChangeKinds.Annotations) && Classifies(KnownName.Sig, PdfChangeKinds.Signing)
                && Classifies(KnownName.Metadata, PdfChangeKinds.Metadata) && Classifies(KnownName.Font, PdfChangeKinds.None)
                && classifier.ClassifyObject(Detached, PdfValue.FromInteger(0), PdfValue.FromInteger(1)) == PdfChangeKinds.Other
                && classifier.ClassifyObject(Detached, removed ? raw : default, removed ? default : raw) == PdfChangeKinds.None;
        });
}
