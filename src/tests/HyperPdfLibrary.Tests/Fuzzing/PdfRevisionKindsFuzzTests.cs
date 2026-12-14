// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which revision changes a page, field, signature widget or markup annotation represents.</summary>
public sealed class PdfRevisionKindsFuzzTests
{
    /// <summary>Markup and widgets are distinguished by subtype even when /Type is absent.</summary>
    [Test]
    public void DictionaryShapeDeterminesTheChange() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (widget, typed, timestamp, hasValue) =>
        {
            var names = new PdfNameTable();
            var target = new PdfDictionary(null);
            target.Set(KnownName.FT, PdfValue.FromName(KnownName.Sig));
            target.Set(KnownName.Subtype, PdfValue.FromName(widget ? KnownName.Widget : KnownName.Text));
            target.Set(KnownName.Rect, PdfValue.FromArray(new(null)));
            if (typed)
            {
                target.Set(KnownName.Type, PdfValue.FromName(KnownName.Annot));
                target.Set(KnownName.T, PdfValue.FromString("A"u8.ToArray()));
            }

            if (hasValue)
            {
                var value = new PdfDictionary(null);
                value.Set(KnownName.Type, PdfValue.FromName(timestamp ? names.Intern("DocTimeStamp") : KnownName.Sig));
                target.Set(KnownName.V, PdfValue.FromDictionary(value));
            }

            var change = PdfRevisionKinds.ClassifyWidgetOrField(1, target, names);
            var fieldKind = timestamp && hasValue ? PdfModificationKinds.SecurityStore : PdfModificationKinds.Signature;
            var kind = widget ? fieldKind : PdfModificationKinds.Annotation;
            return change.Kind == kind && PdfRevisionKinds.KindOfTarget(target, names) == kind && change.FieldName == (typed ? "A" : null);
        });

    /// <summary>Partial field names need supporting entries, and a rectangle does not make an XObject an annotation.</summary>
    [Test]
    public void OtherDictionaryTypesAreNotMarkup() =>
        Gen.OneOf(KnownName.Kids, KnownName.V, KnownName.Parent, KnownName.Contents).Sample(static key =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Image));
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.XObject));
            dictionary.Set(KnownName.Rect, PdfValue.FromArray(new(null)));
            var notMarkup = PdfRevisionKinds.KindOfTarget(dictionary, names) == PdfModificationKinds.None;
            dictionary.Set(KnownName.T, PdfValue.FromString("field"u8.ToArray()));
            dictionary.Set(key, PdfValue.FromInteger(1));
            var kind = PdfRevisionKinds.KindOfTarget(dictionary, names);
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            var page = PdfRevisionKinds.KindOfTarget(dictionary, names);
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Pages));
            return notMarkup && kind == (key == KnownName.Contents ? PdfModificationKinds.None : PdfModificationKinds.FormFill)
                && PdfRevisionKinds.KindOfTarget(null, names) == PdfModificationKinds.None && page == PdfModificationKinds.Pages && PdfRevisionKinds.KindOfTarget(dictionary, names) == page;
        });
}
