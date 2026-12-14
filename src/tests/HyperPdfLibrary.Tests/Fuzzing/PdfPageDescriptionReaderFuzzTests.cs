// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between resources used by the page and dictionaries that only group them.</summary>
public sealed class PdfPageDescriptionReaderFuzzTests
{
    /// <summary>The number of layouts to sample.</summary>
    private const int Samples = 24;

    /// <summary>Following a form's resources does not depend on where its stream was first encountered.</summary>
    [Test]
    public void CollectsNestedResourcesAndOpiDictionaries() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (inherited, missingCategory) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var page = new PdfDictionary(store);
                var form = new PdfDictionary(store);
                form.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Form));
                var formRef = Add(form);
                var contents = new PdfArray(store);
                contents.Add(formRef);
                var contentsId = StoreEditing.Add(store, PdfValue.FromArray(contents));
                page.Set(KnownName.Contents, PdfValue.FromReference(contentsId));
                var font = Add(new(store));
                var opi = new PdfDictionary(store);
                opi.Set(KnownName.Version, font);
                var opiRef = Add(opi);
                form.Set(KnownName.OPI, opiRef);
                var nested = new PdfDictionary(store);
                nested.Set(KnownName.Font, font);
                var fonts = new PdfDictionary(store);
                fonts.Set(KnownName.Font, PdfValue.FromDictionary(nested));
                form.Set(KnownName.Resources, PdfValue.FromDictionary(fonts));
                var group = new PdfDictionary(store);
                group.Set(KnownName.Form, formRef);
                group.Set(KnownName.XObject, formRef);
                group.Set(KnownName.Image, PdfValue.FromInteger(1));
                var resources = new PdfDictionary(store);
                resources.Set(KnownName.XObject, PdfValue.FromDictionary(group));
                if (missingCategory)
                {
                    resources.Set(KnownName.Pattern, PdfValue.FromInteger(1));
                }

                var ancestor = inherited ? new PdfDictionary(store) : page;
                ancestor.Set(KnownName.Resources, PdfValue.FromDictionary(resources));
                if (inherited)
                {
                    page.Set(KnownName.Parent, PdfValue.FromDictionary(ancestor));
                }

                var description = new PdfPageDescription();
                PdfPageDescriptionReader.Collect(store, page, description);
                return description.Described.SetEquals([font.AsReference().Number, opiRef.AsReference().Number, formRef.AsReference().Number])
                    && description.Containers.SetEquals([contentsId.Number]);

                PdfValue Add(PdfDictionary dictionary) => PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromDictionary(dictionary)));
            },
            iter: Samples);

    /// <summary>Parent and direct-form cycles are bounded, and absent resource categories add no object numbers.</summary>
    [Test]
    public void DirectCyclesHaveNoIndirectDependencies() =>
        Gen.Bool.Sample(static cycle =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var store = document.Objects;
            var page = new PdfDictionary(store);
            if (cycle)
            {
                page.Set(KnownName.Parent, PdfValue.FromDictionary(page));
            }

            var noResources = PdfPageDescriptionReader.Resources(page);
            var group = new PdfDictionary(store);
            var resources = new PdfDictionary(store);
            resources.Set(KnownName.XObject, PdfValue.FromDictionary(group));
            var form = new PdfDictionary(store);
            form.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Form));
            form.Set(KnownName.Resources, PdfValue.FromDictionary(resources));
            group.Set(KnownName.Form, PdfValue.FromDictionary(form));
            page.Set(KnownName.Resources, PdfValue.FromDictionary(resources));
            var description = new PdfPageDescription();
            PdfPageDescriptionReader.Collect(store, page, description);
            return noResources.IsNull && description.Containers.Count == 0 && description.Described.Count == 0;
        });
}
