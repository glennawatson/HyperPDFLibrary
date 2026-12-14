// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Portfolio;

namespace HyperPdfLibrary.Document;

/// <summary>Reads document portfolio entries.</summary>
public static class PdfDocumentPortfolio
{
    /// <summary>The initial view of a portfolio that names none.</summary>
    private const string DefaultPortfolioView = "D";

    /// <summary>Gets a value indicating whether the catalog has a <c>/Collection</c> entry.</summary>
    /// <param name="document">The document.</param>
    /// <returns>True when the document has a portfolio collection.</returns>
    public static bool IsPortfolio(PdfDocument document) => document.Catalog.GetDictionary(KnownName.Collection) is not null;

    /// <summary>Gets the portfolio description and the embedded files it lists.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The portfolio, or <see langword="null"/> when the document has no <c>/Collection</c>. Read once until the next edit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PdfPortfolio? GetPortfolio(PdfDocument document) => PdfReadSnapshots.Read(document, PdfReadKind.Portfolio, PdfDocumentPortfolio.ReadPortfolio);

    /// <summary>Reads the portfolio description and the embedded files it lists.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The portfolio, or <see langword="null"/> when the document has no <c>/Collection</c>.</returns>
    private static PdfPortfolio? ReadPortfolio(PdfDocument document)
    {
        if (document.Catalog.GetDictionary(KnownName.Collection) is not { } collection)
        {
            return null;
        }

        var root = collection.Dict("Folders") is { } folders ? PortfolioReader.ReadFolder(folders, 0, [with(ReferenceEqualityComparer.Instance)]) : null;
        return new(
Array.AsReadOnly(PortfolioReader.ReadSchema(document.Objects, collection.Dict("Schema"))),
Array.AsReadOnly(PortfolioReader.ReadSort(collection.Dict("Sort"))),
collection.Text("D"),
collection.NameText("View") ?? PdfDocumentPortfolio.DefaultPortfolioView,
PortfolioReader.ReadColors(collection.Dict("Colors")),
root,
Array.AsReadOnly(PdfDocumentPortfolio.ReadPortfolioItems(document)));
    }

    /// <summary>Maps each embedded file to its collection item.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The items.</returns>
    private static PdfPortfolioItem[] ReadPortfolioItems(PdfDocument document)
    {
        var entries = new List<NameTreeEntry>();
        NameTree.Enumerate(document.Catalog.GetDictionary(KnownName.Names)?.GetDictionary(KnownName.EmbeddedFiles), entries);
        var items = new PdfPortfolioItem[entries.Count];
        for (var i = 0; i < items.Length; i++)
        {
            var entry = entries[i];
            var name = PdfDocumentAttachments.ReadAttachmentName(document, entry.Value, i);
            var folder = PortfolioReader.ReadFolderId(entry.Key.AsStringBytes());
            items[i] = new(i, name, folder, PortfolioReader.ReadItemValues(document.Objects, entry.Value.AsDictionary()?.Dict("CI")));
        }

        return items;
    }
}
