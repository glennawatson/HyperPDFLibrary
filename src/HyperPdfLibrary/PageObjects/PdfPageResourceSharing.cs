// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Content;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.PageObjects;

/// <summary>Makes the resources some content names, such as fonts, pictures and graphics states, available on another page of the same document.</summary>
internal static class PdfPageResourceSharing
{
    /// <summary>Makes the resources some content names available on another page, when none of them means something else there.</summary>
    /// <param name="source">The page content the content came from.</param>
    /// <param name="target">The page content the content goes on.</param>
    /// <param name="bytes">The content.</param>
    /// <returns><see langword="true"/> when the resources are available now; <see langword="false"/> when a name clashes, in which case nothing was added.</returns>
    internal static bool TryShare(PdfPageContent source, PdfPageContent target, ReadOnlySpan<byte> bytes)
    {
        if (!ReferenceEquals(source.Document, target.Document))
        {
            return false;
        }

        var additions = new List<PendingResource>();
        foreach (var key in Used(source.Document.Objects, bytes))
        {
            var resource = Latest(source.Generated, key) ?? Find(source, key);
            if (resource is null)
            {
                continue;
            }

            if (Latest(target.Generated, key) is { } generated && generated != resource)
            {
                return false;
            }

            var current = Find(target, key);
            if (current is null)
            {
                additions.Add(resource);
            }
            else if (current != resource)
            {
                return false;
            }
        }

        target.Pending.AddRange(additions);
        return true;
    }

    /// <summary>Lists the resources of a page that some content names.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="bytes">The content.</param>
    /// <returns>The resources the content names.</returns>
    private static HashSet<ResourceKey> Used(PdfObjectStore store, ReadOnlySpan<byte> bytes)
    {
        var used = new HashSet<ResourceKey>();
        Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
        var reader = new ContentReader(bytes, store.Names, operands);
        while (reader.Next(out var op))
        {
            var first = reader.Operand(0).Name;
            var key = op switch
            {
                ContentOperator.SetFont => new ResourceKey(KnownName.Font, first),
                ContentOperator.PaintXObject => new ResourceKey(KnownName.XObject, first),
                ContentOperator.SetGraphicsState => new ResourceKey(KnownName.ExtGState, first),
                ContentOperator.SetStrokeColorSpace or ContentOperator.SetFillColorSpace => new ResourceKey(KnownName.ColorSpace, first),
                ContentOperator.SetStrokeColorN or ContentOperator.SetFillColorN => new ResourceKey(KnownName.Pattern, reader.Operand(reader.OperandCount - 1).Name),
                ContentOperator.PaintShading => new ResourceKey(KnownName.Shading, first),
                ContentOperator.BeginMarkedContentProperties or ContentOperator.MarkPointProperties => new ResourceKey(KnownName.Properties, reader.Operand(1).Name),
                ContentOperator.BeginInlineImage => new ResourceKey(KnownName.ColorSpace, InlineColorSpace(store, reader.Content[reader.InlineImageDictionary])),
                _ => default,
            };
            if (!key.Name.IsNone)
            {
                _ = used.Add(key);
            }
        }

        return used;
    }

    /// <summary>Gets the named colour space an inline image refers to.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="entries">The inline dictionary entries.</param>
    /// <returns>The colour space's name, including the base space of an indexed image.</returns>
    private static PdfName InlineColorSpace(PdfObjectStore store, ReadOnlySpan<byte> entries)
    {
        var dictionary = PageContentParseXObjects.ReadInlineDictionary(store, entries);
        var space = ImageHeader.Get(dictionary, KnownName.ColorSpace, KnownName.CS, true);
        return space.AsArray() is { } array ? array.GetName(1) : space.AsName();
    }

    /// <summary>Gets a resource that survives regenerating the page content.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="key">The category and resource name.</param>
    /// <returns>The resource, or null when this page does not have it.</returns>
    private static PendingResource? Find(PdfPageContent content, ResourceKey key)
    {
        var pending = Latest(content.Pending, key);
        if (pending is not null)
        {
            return pending;
        }

        var table = content.Resources?.GetDictionary(key.Category);
        return table is not null && table.ContainsKey(key.Name) ? new(key.Category, key.Name, table.GetRaw(key.Name), null) : null;
    }

    /// <summary>Looks up the last assignment of a resource in the order the writer applies them.</summary>
    /// <param name="entries">The resources waiting to be written.</param>
    /// <param name="key">The resource to find.</param>
    /// <returns>The latest assignment, or null when there was none.</returns>
    private static PendingResource? Latest(List<PendingResource> entries, ResourceKey key)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.Category == key.Category && entry.Name == key.Name)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>A resource a page's content names.</summary>
    /// <param name="Category">The category, such as fonts.</param>
    /// <param name="Name">The name in the category's table.</param>
    private readonly record struct ResourceKey(KnownName Category, PdfName Name);
}
