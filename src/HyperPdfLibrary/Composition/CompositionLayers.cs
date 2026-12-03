// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Makes the optional content groups of a composition's layers before its pages are written, and the catalog's
/// <c>/OCProperties</c> after (ISO 32000-2 8.11.4). The default configuration has a name, says which layers start hidden or
/// locked, and lists the layers in a tree by their parents. Usage-driven print, view and export states are written as
/// automatic states, except in a PDF/UA document, which does not allow them.
/// </summary>
internal static class CompositionLayers
{
    /// <summary>The events automatic states can be set for: viewing, printing and exporting.</summary>
    private const int AutomaticEvents = 3;

    /// <summary>The deepest nesting of the layer order, well inside the depth the writer allows below the catalog.</summary>
    private const int MostOrderDepth = 32;

    /// <summary>Makes a group for each layer.</summary>
    /// <param name="state">What the pages are written with.</param>
    /// <param name="env">The layout.</param>
    /// <param name="creator">The document.</param>
    internal static void Create(RenderState state, LayoutEnv env, PdfDocumentCreator creator)
    {
        var builder = creator.Builder;
        var names = builder.Names;
        foreach (var layer in env.Document.Layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Name) || state.Layers.ContainsKey(layer.Name))
            {
                env.Report(PdfComposeIssue.DuplicateTarget, PdfComposeSeverity.Warning, $"The layer name '{layer.Name}' is empty or used twice; only the first is made.");
                continue;
            }

            var group = new PdfDictionary(null);
            group.Set(KnownName.Type, PdfValue.FromName(names.Intern("OCG")));
            group.Set(names.Intern("Name"), PdfValue.FromString(PdfText.Encode(layer.Title ?? layer.Name)));
            if (layer.Usage is { } usage)
            {
                group.Set(names.Intern("Usage"), PdfValue.FromDictionary(CreateUsage(names, usage)));
            }

            state.Layers.Add(layer.Name, builder.Add(PdfValue.FromDictionary(group)));
        }
    }

    /// <summary>Writes the catalog's optional content properties.</summary>
    /// <param name="state">What the pages were written with.</param>
    /// <param name="env">The layout.</param>
    /// <param name="creator">The document.</param>
    internal static void Finish(RenderState state, LayoutEnv env, PdfDocumentCreator creator)
    {
        if (state.Layers.Count == 0)
        {
            return;
        }

        var builder = creator.Builder;
        var names = builder.Names;
        var groups = new PdfArray(null, state.Layers.Count);
        var off = new PdfArray(null, state.Layers.Count);
        var locked = new PdfArray(null, state.Layers.Count);
        foreach (var layer in env.Document.Layers)
        {
            if (!state.Layers.TryGetValue(layer.Name, out var id) || ContainsReference(groups, id))
            {
                continue;
            }

            groups.Add(PdfValue.FromReference(id));
            if (!layer.IsVisible)
            {
                off.Add(PdfValue.FromReference(id));
            }

            if (layer.IsLocked)
            {
                locked.Add(PdfValue.FromReference(id));
            }
        }

        var configuration = new PdfDictionary(null);
        configuration.Set(names.Intern("Name"), PdfValue.FromString(PdfText.Encode("Default")));
        configuration.Set(names.Intern("Order"), PdfValue.FromArray(CreateOrder(env, state, null, [], 0)));
        configuration.Set(names.Intern("OFF"), PdfValue.FromArray(off));
        if (locked.Count > 0)
        {
            configuration.Set(names.Intern("Locked"), PdfValue.FromArray(locked));
        }

        SetAutomaticStates(configuration, env, state, creator);
        var properties = new PdfDictionary(null);
        properties.Set(names.Intern("OCGs"), PdfValue.FromArray(groups));
        properties.Set(names.Intern("D"), PdfValue.FromDictionary(configuration));
        builder.CatalogEntries.Set(names.Intern("OCProperties"), PdfValue.FromDictionary(properties));
    }

    /// <summary>Makes a group's usage dictionary.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="usage">The usage.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary CreateUsage(PdfNameTable names, PdfLayerUsage usage)
    {
        var dictionary = new PdfDictionary(null);
        AddState(names, dictionary, "View", "ViewState", usage.ViewState);
        AddState(names, dictionary, "Print", "PrintState", usage.PrintState);
        AddState(names, dictionary, "Export", "ExportState", usage.ExportState);
        if (usage.Creator is { } creatorName)
        {
            var info = new PdfDictionary(null);
            info.Set(names.Intern("Creator"), PdfValue.FromString(PdfText.Encode(creatorName)));
            info.Set(names.Intern("Subtype"), PdfValue.FromName(names.Intern(usage.CreatorSubtype ?? "Artwork")));
            dictionary.Set(names.Intern("CreatorInfo"), PdfValue.FromDictionary(info));
        }

        return dictionary;
    }

    /// <summary>Adds one usage category with its state.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="usage">The usage dictionary.</param>
    /// <param name="category">The category key.</param>
    /// <param name="entry">The name of the state entry.</param>
    /// <param name="value">The state, or <see langword="null"/> for none.</param>
    private static void AddState(PdfNameTable names, PdfDictionary usage, string category, string entry, bool? value)
    {
        if (value is not { } on)
        {
            return;
        }

        var dictionary = new PdfDictionary(null);
        dictionary.Set(names.Intern(entry), PdfValue.FromName(names.Intern(on ? "ON" : "OFF")));
        usage.Set(names.Intern(category), PdfValue.FromDictionary(dictionary));
    }

    /// <summary>Sets the automatic states that apply the layers' usage when viewing, printing and exporting.</summary>
    /// <param name="configuration">The default configuration.</param>
    /// <param name="env">The layout.</param>
    /// <param name="state">What the pages were written with.</param>
    /// <param name="creator">The document.</param>
    private static void SetAutomaticStates(PdfDictionary configuration, LayoutEnv env, RenderState state, PdfDocumentCreator creator)
    {
        var names = creator.Builder.Names;
        var states = new PdfArray(null, AutomaticEvents);
        AddAutomatic(names, states, env, state, "View", static u => u.ViewState);
        AddAutomatic(names, states, env, state, "Print", static u => u.PrintState);
        AddAutomatic(names, states, env, state, "Export", static u => u.ExportState);
        if (states.Count == 0)
        {
            return;
        }

        if (creator.Options.UaClaim != PdfUaConformance.None)
        {
            const string Message = "PDF/UA does not allow automatic layer states, so the layers' print, view and export usage is written without them.";
            env.Report(PdfComposeIssue.ProfileRestriction, PdfComposeSeverity.Warning, Message);
            return;
        }

        configuration.Set(names.Intern("AS"), PdfValue.FromArray(states));
    }

    /// <summary>Adds the automatic state of one event, when any layer has usage for it.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="states">The automatic states.</param>
    /// <param name="env">The layout.</param>
    /// <param name="state">What the pages were written with.</param>
    /// <param name="category">The event and usage category.</param>
    /// <param name="read">Reads a layer's state for the category.</param>
    private static void AddAutomatic(PdfNameTable names, PdfArray states, LayoutEnv env, RenderState state, string category, Func<PdfLayerUsage, bool?> read)
    {
        var groups = new PdfArray(null, state.Layers.Count);
        foreach (var layer in env.Document.Layers)
        {
            if (layer.Usage is { } usage && read(usage) is not null && state.Layers.TryGetValue(layer.Name, out var id) && !ContainsReference(groups, id))
            {
                groups.Add(PdfValue.FromReference(id));
            }
        }

        if (groups.Count == 0)
        {
            return;
        }

        var categories = new PdfArray(null, 1);
        categories.Add(PdfValue.FromName(names.Intern(category)));
        var entry = new PdfDictionary(null);
        entry.Set(names.Intern("Event"), PdfValue.FromName(names.Intern(category)));
        entry.Set(names.Intern("OCGs"), PdfValue.FromArray(groups));
        entry.Set(names.Intern("Category"), PdfValue.FromArray(categories));
        states.Add(PdfValue.FromDictionary(entry));
    }

    /// <summary>Makes the order array of the layers under a parent: each layer, followed by an array of its children when it has some.</summary>
    /// <param name="env">The layout.</param>
    /// <param name="state">What the pages were written with.</param>
    /// <param name="parent">The parent's name, or <see langword="null"/> for the top level.</param>
    /// <param name="placed">The layers already in the order, so a repeated name nested under itself is listed once.</param>
    /// <param name="depth">How deep the parent is.</param>
    /// <returns>The array.</returns>
    private static PdfArray CreateOrder(LayoutEnv env, RenderState state, string? parent, HashSet<PdfObjectId> placed, int depth)
    {
        var order = new PdfArray(null, state.Layers.Count);

        // Layers nested deeper than this are left out of the order, which keeps it within the depth a file can be written with.
        if (depth > MostOrderDepth)
        {
            return order;
        }

        foreach (var layer in env.Document.Layers)
        {
            var top = layer.Parent is null || !state.Layers.ContainsKey(layer.Parent);
            var matches = parent is null ? top : string.Equals(layer.Parent, parent, StringComparison.Ordinal);
            if (!matches || !state.Layers.TryGetValue(layer.Name, out var id) || !placed.Add(id))
            {
                continue;
            }

            order.Add(PdfValue.FromReference(id));
            var children = CreateOrder(env, state, layer.Name, placed, depth + 1);
            if (children.Count > 0)
            {
                order.Add(PdfValue.FromArray(children));
            }
        }

        return order;
    }

    /// <summary>Determines whether an array already holds a reference.</summary>
    /// <param name="array">The array.</param>
    /// <param name="id">The reference.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool ContainsReference(PdfArray array, PdfObjectId id)
    {
        for (var i = 0; i < array.Count; i++)
        {
            if (array.GetRaw(i).AsReference() == id)
            {
                return true;
            }
        }

        return false;
    }
}
