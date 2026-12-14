// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.PageObjects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that applying a page promotes edited forms and resolves resources into the document being saved.</summary>
public sealed class PdfPageContentApplicationFuzzTests
{
    /// <summary>Samples of edited documents to save and reopen.</summary>
    private const int Samples = 24;

    /// <summary>Content compression does not require a store or an active open context.</summary>
    [Test]
    public void StreamCompressionPreservesBytesWithoutScratchPools() =>
        FuzzInputs.Bytes.Sample(static data =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            doc.Objects.Context = null;
            var detached = PdfPageContentApplication.CreateStream(new(null), data);
            var attached = PdfPageContentApplication.CreateStream(new(doc.Objects), data);
            return detached.DecodeToArray(budget.Token).AsSpan().SequenceEqual(data) && attached.DecodeToArray(budget.Token).AsSpan().SequenceEqual(data);
        });

    /// <summary>A nested form can only be applied through the page that draws it. Its edits survive both regeneration modes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task NestedFormRetainsItsEditsAndResources() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (resource, rewrite, value) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
                using var budget = FuzzInputs.Budget();
                var page = await PdfPageContentReader.ReadAsync(doc, 0, budget.Token);
                var form = page.Objects.OfType<PdfFormObject>().Single().GetContent();
                await Assert.That(() => PdfPageContentApplication.Apply(form)).Throws<InvalidOperationException>();
                await Assert.That(() => PdfPageContentObjectCopy.CreateForm(form, form.Objects[0])).Throws<InvalidOperationException>();
                var key = doc.Objects.Names.Intern("chosen"u8);
                if (resource)
                {
                    var properties = new PdfDictionary(doc.Objects);
                    properties.Set(KnownName.MCID, PdfValue.FromInteger(value));
                    PdfPageContentEditing.AddResource(form, KnownName.Properties, key, PdfValue.FromDictionary(properties));
                }

                PdfPageContentEditing.Append(form, "0 0 1 1 re f"u8);
                if (rewrite)
                {
                    PdfPageContentApplication.Apply(page, PdfRegenerateMode.Rewrite);
                }
                else
                {
                    await PdfPageContentApplication.ApplyAsync(page, budget.Token);
                }

                using var saved = PdfDocumentReader.Open(PdfCompactWriter.Save(doc.Objects, PdfCompactOptions.Default), null);
                var reopened = await PdfPageContentReader.ReadAsync(saved, 0, budget.Token);
                var inner = reopened.Objects.OfType<PdfFormObject>().Single().GetContent();
                var found = inner.Resources?.GetDictionary(KnownName.Properties)?.GetDictionary(saved.Objects.Names.Intern("chosen"u8));
                await Assert.That(inner.Objects.Count).IsEqualTo(form.Objects.Count + 1);
                await Assert.That(found?.GetInt32(KnownName.MCID)).IsEqualTo(resource ? (int?)value : null);
                await Assert.That(reopened.Objects.Select(static item => item.Kind).SequenceEqual(page.Objects.Select(static item => item.Kind))).IsTrue();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That((await PdfPageContentReader.ReadAsync(doc, 0, budget.Token)).Objects.OfType<PdfFormObject>().Single().GetContent().Objects.Count).IsEqualTo(1);
            },
            iter: Samples);
}
