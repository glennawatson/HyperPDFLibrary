// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Robustness;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>One save leaves every page with a usable /Resources, whatever the page tree held, so a second save changes nothing.</summary>
public sealed class PageResourcesRepairFuzzTests
{
    /// <summary>A /Resources entry a page can use.</summary>
    private const string UsableResources = "/Resources << /ProcSet [/PDF] >>";

    /// <summary>A catalog whose page tree is object 2.</summary>
    private const string CatalogOverNodeTwo = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A catalog that names no page tree.</summary>
    private const string CatalogWithoutPages = "<< /Type /Catalog >>";

    /// <summary>A page listed under object 2.</summary>
    private const string PageOfNodeTwo = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>";

    /// <summary>Gets an entry that is missing, dangling, of the wrong type or usable.</summary>
    private static Gen<string> Entries { get; } = Gen.OneOf(string.Empty, "/Resources 9 0 R", "/Resources 5", UsableResources);

    /// <summary>The saved page finds a resource dictionary, its own or inherited, and saving the copy again gives the same document.</summary>
    [Test]
    public void OneSaveSettlesPageResources() =>
        Gen.Select(Entries, Entries).Sample(static (node, page) =>
        {
            var file = MiniPdf.Build(
                CatalogOverNodeTwo,
                string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [3 0 R] /Count 1 {node} >>"),
                string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] {page} >>"));
            using var document = PdfDocumentReader.Open(file, null);
            using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
            using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
            var pages = first.Objects.Catalog.GetDictionary(KnownName.Pages);
            var saved = pages?.GetArray(KnownName.Kids)?.GetDictionary(0);
            var resources = saved?.GetRaw(KnownName.Resources).IsNull == true ? pages?.GetDictionary(KnownName.Resources) : saved?.GetDictionary(KnownName.Resources);
            return resources is not null && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
        });

    /// <summary>
    /// A page tree node written inside /Kids keeps its pages through a save, whether or not it or the root supplies their
    /// resources, and a second save changes nothing.
    /// </summary>
    [Test]
    public void InlinePageTreeNodesKeepTheirPages() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Flag()),
                Gen.Const(shape.Flag()),
                Gen.Const(shape.Pick(string.Empty, "3 0 R", "<< /Type /Page /MediaBox [0 0 10 10] >>", "<< /Note 1 >>", "<< /Kids [3 0 R] >>"))))
            .Sample(static (inherited, nested, sibling) =>
            {
                var resources = inherited ? UsableResources : string.Empty;
                var inline = $"<< /Type /Pages /Kids [4 0 R 5 0 R] {resources} >>";
                var file = MiniPdf.Build(
                    CatalogOverNodeTwo,
                    $"<< /Type /Pages /Kids [{(nested ? $"<< /Kids [{inline}] >>" : inline)} {sibling}] /Count 2 >>",
                    PageOfNodeTwo,
                    PageOfNodeTwo,
                    "<< /Parent 2 0 R /MediaBox [0 0 612 792] >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
                return first.PageCount == document.PageCount
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });

    /// <summary>
    /// A page tree written inside the catalog keeps every page the reader found, including one whose type is damaged, and a
    /// second save changes nothing.
    /// </summary>
    [Test]
    public void PageTreesInsideTheCatalogKeepTheirPages() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Flag()),
                Gen.Const(shape.Pick("2 0 R 3 0 R", "<< /Kids [2 0 R 3 0 R] >>", "<< /Type /Page /MediaBox [0 0 10 10] >>", string.Empty, "99 0 R")),
                Gen.Const(shape.Pick(string.Empty, "/Type /Pages", "/Type /Page"))))
            .Sample(static (inherited, kids, type) =>
            {
                var resources = inherited ? UsableResources : string.Empty;
                var file = MiniPdf.Build(
                    $"<< /Type /Catalog /Pages << {type} /Kids [{kids}] {resources} >> >>",
                    "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 612 792] >>",
                    "<< /Kind /Damaged /Parent 9 0 R /MediaBox [0 0 612 792] >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);

                // An incremental save only repairs what it writes, so it needs a change to write.
                _ = StoreEditing.Add(document.Objects, PdfValue.FromInteger(0));
                using var updated = PdfDocumentReader.Open(PdfIncrementalWriter.Save(document.Objects), null);
                return first.PageCount == document.PageCount && updated.PageCount == document.PageCount
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });

    /// <summary>A catalog whose /Pages is no page tree is read through the same node a save names, so no page appears or goes.</summary>
    [Test]
    public void UnusablePageTreeEntriesReadAsTheyAreSaved() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick("<< /Type /Catalog /Pages 2 >>", "<< /Type /Page /Kids [] >>", "<< /Kids [] >>", "7", string.Empty, "99 0 R")),
                Gen.Const(shape.Flag())))
            .Sample(static (entry, tree) =>
            {
                var file = MiniPdf.Build(
                    $"<< /Type /Catalog /Pages {(entry.Length == 0 ? "null" : entry)} >>",
                    tree ? "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>" : "<< >>",
                    PageOfNodeTwo,
                    "<< /Kind /Damaged /Parent 2 0 R /MediaBox [0 0 612 792] >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
                return first.PageCount == document.PageCount
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });

    /// <summary>What a page inherited from an old parent is checked like its own when a save rebuilds the tree.</summary>
    [Test]
    public void InheritedAttributesAreFixedInOneSave() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick("MediaBox", "CropBox")),
                Gen.Const(shape.Pick("[0 0 20]", "[100 100 0 0]", "[0 0 100 100]", "7")),
                Gen.Const(shape.Flag())))
            .Sample(static (key, box, resources) =>
            {
                var inherited = resources ? UsableResources : string.Empty;
                var file = MiniPdf.Build(
                    CatalogWithoutPages,
                    $"<< /Type /Page /Parent << /{key} {box} {inherited} >> >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
                return first.PageCount == 1
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });

    /// <summary>Values nested deeper than a writer accepts do not stop a save that looks for a number for the page tree root.</summary>
    [Test]
    public void ValuesNestedTooDeepAreNotSearchedForANumber() =>
        Gen.Int[1, byte.MaxValue].Sample(static extra =>
        {
            var file = MiniPdf.Build(CatalogWithoutPages, "<< /Type /Page >>");
            using var document = PdfDocumentReader.Open(file, null);
            var value = PdfValue.FromInteger(0);
            for (var depth = 0; depth <= PdfLimits.MaxNesting + extra; depth++)
            {
                var array = new PdfArray(document.Objects, 1);
                array.Add(value);
                value = PdfValue.FromArray(array);
            }

            // Nothing refers to the new object, so it is searched but never written.
            _ = StoreEditing.Add(document.Objects, value);
            using var saved = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
            return saved.PageCount == 1;
        });

    /// <summary>A reference to a missing object stays missing when a save makes the page tree root, whatever number it names.</summary>
    [Test]
    public void DanglingReferencesStayMissingBesideAMadeRoot() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick(CatalogWithoutPages, "<< /Type /Catalog /Pages << /Kids [2 0 R] >> >>")),
                Gen.Const(shape.Pick("3 0 R", "4 0 R", "9 0 R")),
                Gen.Const(shape.Pick("MediaBox", "CropBox", "Resources", "Annots"))))
            .Sample(static (catalog, missing, key) =>
            {
                var file = MiniPdf.Build(
                    catalog,
                    string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /{key} {missing} >>"));
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
                return first.PageCount == document.PageCount
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });

    /// <summary>A catalog written inside the trailer is given an object number, so the saved copy keeps every page.</summary>
    [Test]
    public void CatalogsWrittenInTheTrailerKeepTheirPages() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick(CatalogOverNodeTwo, "<< /Pages 2 0 R >>", "<< /Size 4 >>", "<< /Type /Catalog >>")),
                Gen.Const(shape.Pick(CatalogOverNodeTwo, "<< /Type /Catines >>")),
                Gen.Const(shape.Pick("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Kids [3 0 R] >>")),
                Gen.Const(shape.Flag())))
            .Sample(static (written, first, tree, recovery) =>
            {
                var file = MiniPdf.BuildWithTrailer($"/Root {written}", first, tree, PageOfNodeTwo);
                var options = PdfOpenOptions.Default with { Recovery = recovery };
                using var document = PdfDocumentReader.OpenWith(file, options);
                using var saved = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var again = PdfDocumentReader.Open(PdfCompactWriter.Save(saved.Objects, PdfCompactOptions.Default), null);
                return saved.PageCount == document.PageCount && saved.Objects.Trailer.GetRaw(KnownName.Root).IsReference
                    && ObjectDescriber.DescribeGraph(saved.Objects) == ObjectDescriber.DescribeGraph(again.Objects);
            });

    /// <summary>A catalog that is also its own page tree stays a catalog, and saving the copy again gives the same document.</summary>
    [Test]
    public void ACatalogUsedAsItsPageTreeStaysTheCatalog() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick(string.Empty, "/Kids [2 0 R]", "/Kids []", "/Kids [1 0 R]")),
                Gen.Const(shape.Pick(string.Empty, "/Type /Catalog", "/Type /Page"))))
            .Sample(static (kids, type) =>
            {
                var file = MiniPdf.Build(
                    string.Create(CultureInfo.InvariantCulture, $"<< {type} /Pages 1 0 R {kids} >>"),
                    "<< /Type /Page /Parent 1 0 R /MediaBox [0 0 612 792] >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var first = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                using var second = PdfDocumentReader.Open(PdfCompactWriter.Save(first.Objects, PdfCompactOptions.Default), null);
                return first.Objects.Catalog.IsName(KnownName.Type, KnownName.Catalog)
                    && first.PageCount == document.PageCount
                    && ObjectDescriber.DescribeGraph(first.Objects) == ObjectDescriber.DescribeGraph(second.Objects);
            });
}
