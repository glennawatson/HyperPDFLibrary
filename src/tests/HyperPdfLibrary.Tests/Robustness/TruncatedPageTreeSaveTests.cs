// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Robustness;

/// <summary>Tests saving a document whose page tree is cut off part way through its /Kids.</summary>
public sealed class TruncatedPageTreeSaveTests
{
    /// <summary>
    /// Gets a document whose page tree node is cut off just after its first kid's object number, as damage that cuts a file
    /// short leaves it. Two pages exist, but the page tree does not list them.
    /// </summary>
    private static ReadOnlySpan<byte> CutKids => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 3 0 R >>
        endobj
        2 0 obj
        << /Type /Page /Parent 3 0 R /MediaBox [0 0 200 100] /Resources << >> >>
        endobj
        4 0 obj
        << /Type /Page /Parent 3 0 R /MediaBox [0 0 100 200] /Resources << >> >>
        endobj
        3 0 obj
        << /Type /Pages /Kids [2 ef
        trailer
        << /Size 5 /Root 1 0 R >>
        %%EOF
        """u8;

    /// <summary>
    /// Gets a document whose page names, as its /Parent, a page tree node that holds /Resources but does not list it. The node
    /// that lists the page holds none, so the page has no resources.
    /// </summary>
    private static ReadOnlySpan<byte> WrongParent => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [3 0 R] /Count 1 >>
        endobj
        3 0 obj
        << /Type /Page /Parent 4 0 R /MediaBox [0 0 200 100] >>
        endobj
        4 0 obj
        << /Type /Pages /Kids [] /Count 0 /Resources << /ProcSet [/PDF] >> >>
        endobj
        trailer
        << /Size 5 /Root 1 0 R >>
        %%EOF
        """u8;

    /// <summary>
    /// Gets a document whose catalog names no page tree but carries /Kids itself, and whose only page names the catalog as its
    /// /Parent, so climbing from the page leads to the catalog.
    /// </summary>
    private static ReadOnlySpan<byte> CatalogWithKids => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Kids [2 0 R] /Count 1 >>
        endobj
        2 0 obj
        << /Type /Page /Parent 1 0 R /MediaBox [0 0 200 100] /Resources << >> >>
        endobj
        trailer
        << /Size 3 /Root 1 0 R >>
        %%EOF
        """u8;

    /// <summary>Verifies a catalog that carries /Kids is not taken as the page tree, so the saved copy keeps its page and saving again changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CatalogWithKids_IsNotThePageTree()
    {
        using var store = StoreOpening.Open(CatalogWithKids.ToArray(), null);
        var read = PdfPageSet.Read(store).Count;
        using var first = StoreOpening.Open(PdfCompactWriter.Save(store, PdfCompactOptions.Default), null);
        using var second = StoreOpening.Open(PdfCompactWriter.Save(first, PdfCompactOptions.Default), null);

        await Assert.That(read).IsEqualTo(1);
        await Assert.That(PdfPageSet.Read(first).Count).IsEqualTo(read);
        await Assert.That(ObjectDescriber.DescribeGraph(second)).IsEqualTo(ObjectDescriber.DescribeGraph(first));
    }

    /// <summary>Verifies saving a page whose /Parent is wrong gives it the resources it needs the first time, so saving again changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WrongParent_SavesTheSameTwice()
    {
        using var store = StoreOpening.Open(WrongParent.ToArray(), null);
        using var first = StoreOpening.Open(PdfCompactWriter.Save(store, PdfCompactOptions.Default), null);
        using var second = StoreOpening.Open(PdfCompactWriter.Save(first, PdfCompactOptions.Default), null);

        await Assert.That(ObjectDescriber.DescribeGraph(second)).IsEqualTo(ObjectDescriber.DescribeGraph(first));
    }

    /// <summary>Verifies a saved copy of a document with a cut-off page tree has the same pages the document was read with.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SavedCopy_KeepsThePagesRead()
    {
        using var store = StoreOpening.Open(CutKids.ToArray(), null);
        var read = PdfPageSet.Read(store).Count;
        using var saved = StoreOpening.Open(PdfCompactWriter.Save(store, PdfCompactOptions.Default), null);

        await Assert.That(PdfPageSet.Read(saved).Count).IsEqualTo(read);
    }
}
