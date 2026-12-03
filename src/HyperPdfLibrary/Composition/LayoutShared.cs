// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// What every part of one layout pass shares, the body and the headers, footers and table cells alike: the options, the values the
/// pass before found, the notes and the places of named blocks.
/// </summary>
[DebuggerDisplay("LayoutShared: {Diagnostics.Count} notes")]
internal sealed class LayoutShared
{
    /// <summary>Left edges closer than this are the same column, so pieces of a block on one page are joined.</summary>
    private const float SameEdge = 0.01F;

    /// <summary>The notes reported so far, so the same note made on every page is reported once.</summary>
    private readonly HashSet<PdfComposeDiagnostic> _seen = [];

    /// <summary>The places of named blocks, by id.</summary>
    private readonly Dictionary<string, List<PdfLayoutFragment>> _fragments = [with(StringComparer.Ordinal)];

    /// <summary>The ids of named blocks in the order they were first placed.</summary>
    private readonly List<string> _order = [];

    /// <summary>The number given to the last column region.</summary>
    private int _region;

    /// <summary>Initializes a new instance of the <see cref="LayoutShared"/> class.</summary>
    /// <param name="options">How the composition is laid out.</param>
    /// <param name="previous">What the pass before found, or <see langword="null"/> for the first pass.</param>
    internal LayoutShared(PdfComposeOptions options, LayoutResolution? previous)
    {
        Options = options;
        Previous = previous;
    }

    /// <summary>Gets how the composition is laid out.</summary>
    internal PdfComposeOptions Options { get; }

    /// <summary>Gets what the pass before found, or <see langword="null"/> for the first pass.</summary>
    internal LayoutResolution? Previous { get; }

    /// <summary>Gets what this pass finds.</summary>
    internal LayoutResolution Current { get; } = new();

    /// <summary>Gets the notes, in the order they were made.</summary>
    internal List<PdfComposeDiagnostic> Diagnostics { get; } = [];

    /// <summary>Gets the notes in plain words, in the order they were made.</summary>
    internal List<string> Warnings { get; } = [];

    /// <summary>Gets the targets whose text shows the text of other targets, by name, for finding loops.</summary>
    internal Dictionary<string, List<string>> TextReferences { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets or sets a value indicating whether the pass showed a value that only a later pass knows for sure, so another pass is needed.</summary>
    internal bool UsesForwardValues { get; set; }

    /// <summary>Reports something that could not be done as asked.</summary>
    /// <param name="issue">What it is about.</param>
    /// <param name="severity">How serious it is.</param>
    /// <param name="message">The note in plain words.</param>
    /// <param name="blockId">The id of the block it is about, or <see langword="null"/>.</param>
    /// <param name="page">The page it is about, or zero.</param>
    internal void Report(PdfComposeIssue issue, PdfComposeSeverity severity, string message, string? blockId, int page)
    {
        var diagnostic = new PdfComposeDiagnostic(issue, severity, message) { BlockId = blockId, PageNumber = page };
        if (!_seen.Add(diagnostic))
        {
            return;
        }

        Diagnostics.Add(diagnostic);
        Warnings.Add(message);
    }

    /// <summary>Records where part of a named block landed, joining it to the part before when it continues it on the same page and column.</summary>
    /// <param name="id">The block's id.</param>
    /// <param name="page">The page, counted from 1.</param>
    /// <param name="bounds">The area the part takes.</param>
    internal void AddFragment(string id, int page, PdfCanvasBox bounds)
    {
        if (!Options.CaptureLayout)
        {
            return;
        }

        if (!_fragments.TryGetValue(id, out var list))
        {
            list = [];
            _fragments.Add(id, list);
            _order.Add(id);
        }

        if (list.Count > 0 && list[^1].PageNumber == page && MathF.Abs(list[^1].Bounds.X - bounds.X) < SameEdge)
        {
            var last = list[^1].Bounds;
            var top = MathF.Max(last.Top, bounds.Top);
            var bottom = MathF.Min(last.Y, bounds.Y);
            var right = MathF.Max(last.Right, bounds.Right);
            list[^1] = new(page, new(last.X, bottom, right - last.X, top - bottom));
            return;
        }

        list.Add(new(page, bounds));
    }

    /// <summary>Gives out the number of the next column region.</summary>
    /// <returns>The number, counted from 1.</returns>
    internal int NextRegion() => ++_region;

    /// <summary>Gets the places of the named blocks, in the order they were first placed.</summary>
    /// <returns>The blocks.</returns>
    internal List<PdfLayoutBlock> GetBlocks()
    {
        var blocks = new List<PdfLayoutBlock>(_order.Count);
        foreach (var id in _order)
        {
            blocks.Add(new(id, [.. _fragments[id]]));
        }

        return blocks;
    }
}
