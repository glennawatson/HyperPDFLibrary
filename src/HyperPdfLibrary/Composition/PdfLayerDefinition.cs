// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Layers;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A layer (an optional content group, ISO 32000-2 8.11) that blocks name in <see cref="PdfBlock.Layer"/>. A reader can show or
/// hide it, and its usage can keep it off print or export. Hiding a layer hides content; it does not remove it from the file, so
/// a layer is never a way to redact.
/// </summary>
/// <param name="Name">The name blocks use to put content in the layer, unique in the composition.</param>
[DebuggerDisplay("PdfLayerDefinition: {Name}")]
public sealed record PdfLayerDefinition(string Name)
{
    /// <summary>Gets the name a reader shows for the layer, or <see langword="null"/> to show <see cref="Name"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets a value indicating whether the layer is shown when the document opens.</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Gets a value indicating whether a reader keeps the user from changing whether the layer shows.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Gets whether the layer is shown on screen, printed and exported regardless of its state, or <see langword="null"/> for no usage rules.</summary>
    public PdfLayerUsage? Usage { get; init; }

    /// <summary>Gets the <see cref="Name"/> of the layer this one is listed under in a reader's layer panel, or <see langword="null"/> for a top level layer.</summary>
    public string? Parent { get; init; }
}
