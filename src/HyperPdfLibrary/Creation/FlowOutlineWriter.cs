// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Creation;

/// <summary>Writes the document outline from the entries flow headings recorded, through the composer's outline writer.</summary>
internal static class FlowOutlineWriter
{
    /// <summary>Writes the outline and makes the viewer open with it shown.</summary>
    /// <param name="builder">The document.</param>
    /// <param name="entries">The entries in reading order, at least one.</param>
    internal static void Write(PdfDocumentBuilder builder, List<FlowOutlineEntry> entries)
    {
        // The composer's writer looks destinations up by name and page number; each entry gets its own name and page slot.
        var outline = new List<OutlineEntry>(entries.Count);
        var destinations = new Dictionary<string, DestinationPoint>(entries.Count, StringComparer.Ordinal);
        var pages = new List<PdfObjectId>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var name = i.ToString(CultureInfo.InvariantCulture);
            pages.Add(entry.Page);
            destinations[name] = new(i + 1, entry.Left, entry.Top);
            outline.Add(new(entry.Level, entry.Title, name));
        }

        // The caller passes at least one entry and every entry has its destination, so there is always an outline to name.
        var root = OutlineWriter.Write(builder, outline, destinations, pages);
        builder.CatalogEntries.Set(KnownName.Outlines, PdfValue.FromReference(root));
        builder.CatalogEntries.Set(builder.Names.Intern("PageMode"), PdfValue.FromName(builder.Names.Intern("UseOutlines")));
    }
}
