// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field tree traversal at the depth boundary and across repeated references.</summary>
public sealed class InterchangeFieldExporterFuzzTests
{
    /// <summary>Read a repeated indirect field once, count nesting from the root and preserve the rich value independently of the plain one.</summary>
    [Test]
    public void FieldTreeVisitsEachIndirectFieldOnce() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, beyondLimit, streamText) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var store = document.Objects;
            var field = new PdfDictionary(store);
            var text = $"item-{value}";
            var rich = PdfText.Encode(text);
            field.Set(KnownName.T, PdfValue.FromString("Leaf"u8.ToArray()));
            field.Set(KnownName.FT, PdfValue.FromName(KnownName.Tx));
            field.Set(KnownName.V, PdfValue.FromString(rich));
            field.Set(store.Names.Intern("RV"), streamText ? PdfValue.FromStream(new(new(store), rich)) : PdfValue.FromString(rich));
            var id = StoreEditing.Add(store, PdfValue.FromDictionary(field));
            var deepest = new PdfArray(store, [PdfValue.FromReference(id), PdfValue.FromReference(id)]);
            var levels = PdfLimits.MaxNesting + (beyondLimit ? 1 : 0);
            var fields = deepest;
            for (var i = 1; i < levels; i++)
            {
                var parent = new PdfDictionary(store);
                if (i != levels - 1)
                {
                    parent.Set(KnownName.T, PdfValue.FromString("P"u8.ToArray()));
                }

                parent.Set(KnownName.Kids, PdfValue.FromArray(fields));
                fields = new(store, [PdfValue.FromDictionary(parent)]);
            }

            var form = new PdfDictionary(store);
            form.Set(KnownName.Fields, PdfValue.FromArray(fields));
            document.Catalog.Set(KnownName.AcroForm, PdfValue.FromDictionary(form));
            var found = PdfInterchange.Export(document, PdfInterchangeContent.Fields).Fields;
            return beyondLimit ? found.Count == 0 : found.Single() is { } result && result.Name.EndsWith(".Leaf", StringComparison.Ordinal) && result.Value == text && result.RichText == text;
        });
}
