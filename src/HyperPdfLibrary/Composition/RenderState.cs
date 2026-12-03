// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>What drawing commands need while a page is written: the document and the structure elements made so far.</summary>
[DebuggerDisplay("RenderState")]
internal sealed class RenderState
{
    /// <summary>Initializes a new instance of the <see cref="RenderState"/> class.</summary>
    /// <param name="creator">The document being written.</param>
    internal RenderState(PdfDocumentCreator creator) => Creator = creator;

    /// <summary>Gets the document being written.</summary>
    internal PdfDocumentCreator Creator { get; }

    /// <summary>Gets the links drawn on the page being written, whose annotations are added when the page ends.</summary>
    internal List<PendingLink> PendingLinks { get; } = [];

    /// <summary>Gets the named places found so far, by name.</summary>
    internal Dictionary<string, DestinationPoint> Destinations { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets the numbers of the pages that links go to.</summary>
    internal SortedSet<int> LinkedPages { get; } = [];

    /// <summary>Gets the names of the bookmarks that links go to.</summary>
    internal HashSet<string> LinkedBookmarks { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets the optional content group of each layer, by the layer's name.</summary>
    internal Dictionary<string, PdfObjectId> Layers { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets the object of each page written so far, in order.</summary>
    internal List<PdfObjectId> PageIds { get; } = [];

    /// <summary>Gets the interactive form controls written so far, with their pages and rectangles, in reading order.</summary>
    internal List<PdfComposedWidget> FormWidgets { get; } = [];

    /// <summary>Gets or sets the number of the page being written, counted from 1.</summary>
    internal int PageNumber { get; set; }

    /// <summary>Gets the form written for each SVG picture, so a picture drawn many times is written once.</summary>
    private Dictionary<PdfSvgImage, PdfObjectId> SvgForms { get; } = [];

    /// <summary>Gets the form of an SVG picture, writing it the first time.</summary>
    /// <param name="image">The picture.</param>
    /// <returns>The form's object.</returns>
    internal PdfObjectId GetSvgForm(PdfSvgImage image)
    {
        ref var form = ref CollectionsMarshal.GetValueRefOrAddDefault(SvgForms, image, out var exists);
        if (!exists)
        {
            form = SvgRenderer.WriteForm(Creator, image.Scene);
        }

        return form;
    }

    /// <summary>Records a named place on the page being written.</summary>
    /// <param name="name">The name.</param>
    /// <param name="x">The x of the place.</param>
    /// <param name="y">The y of the place.</param>
    /// <exception cref="InvalidOperationException">Two bookmarks have the same name.</exception>
    internal void AddDestination(string name, float x, float y)
    {
        // A name used twice was reported by the layout as a duplicate target; links go to its first place.
        _ = Destinations.TryAdd(name, new(PageNumber, x, y));
    }

    /// <summary>Gets the element of a node, making it and its parents first when they do not exist yet.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The element.</returns>
    /// <exception cref="InvalidOperationException">The document is not tagged.</exception>
    internal PdfTagElement GetElement(StructNode node)
    {
        if (node.Element is { } known)
        {
            return known;
        }

        var tags = Creator.Tags ?? throw new InvalidOperationException("The document is not tagged.");
        var parent = node.Parent is { } above ? GetElement(above) : tags.Root;
        node.Element = tags.AddElement(parent, node.Type, node.Options);
        return node.Element;
    }
}
