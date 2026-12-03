// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>What laying out a document shares: the document, its styles, the footnote counter and the values fields show.</summary>
[DebuggerDisplay("LayoutEnv: {Document.Sections.Count} sections")]
internal sealed class LayoutEnv
{
    /// <summary>The last number given to a caption, by its kind, and for section numbering by kind and section.</summary>
    private readonly Dictionary<string, int> _captions = [with(StringComparer.Ordinal)];

    /// <summary>The next number to give an outline destination.</summary>
    private int _nextOutline;

    /// <summary>Initializes a new instance of the <see cref="LayoutEnv"/> class for a single pass with the default options.</summary>
    /// <param name="document">The document.</param>
    /// <param name="now">The date and time fields show.</param>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    internal LayoutEnv(PdfComposition document, DateTimeOffset now, bool tagged)
        : this(document, now, tagged, new(PdfComposeOptions.Default, null), true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="LayoutEnv"/> class.</summary>
    /// <param name="document">The document.</param>
    /// <param name="now">The date and time fields show.</param>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="shared">What the whole pass shares.</param>
    /// <param name="primary">Whether the environment lays out the body, which records headings, captions and targets.</param>
    internal LayoutEnv(PdfComposition document, DateTimeOffset now, bool tagged, LayoutShared shared, bool primary)
    {
        Document = document;
        Now = now;
        Tagged = tagged;
        Shared = shared;
        IsPrimary = primary;
        Fields = new(1, PdfNumberFormat.Decimal, 1, 1, 1, now, document.Title, document.Author);
    }

    /// <summary>Gets the document.</summary>
    internal PdfComposition Document { get; }

    /// <summary>Gets the date and time fields show.</summary>
    internal DateTimeOffset Now { get; }

    /// <summary>Gets a value indicating whether the document has a structure tree.</summary>
    internal bool Tagged { get; }

    /// <summary>Gets what the whole pass shares.</summary>
    internal LayoutShared Shared { get; }

    /// <summary>Gets a value indicating whether the environment lays out the body, which records headings, captions and targets.</summary>
    internal bool IsPrimary { get; }

    /// <summary>Gets the layout options.</summary>
    internal PdfComposeOptions Options => Shared.Options;

    /// <summary>Gets the styles.</summary>
    internal PdfStyleSheet Styles => Document.Styles;

    /// <summary>Gets the footnote counter.</summary>
    internal NoteNumbers Notes { get; } = new();

    /// <summary>Gets the endnotes met so far that no endnote list has shown yet.</summary>
    internal List<PendingEndnote> Endnotes { get; } = [];

    /// <summary>Gets or sets the number given to the last endnote.</summary>
    internal int EndnoteNumber { get; set; }

    /// <summary>Gets or sets the count of endnotes in the whole document, which names their destinations.</summary>
    internal int EndnoteSequence { get; set; }

    /// <summary>Gets the notes of the document, which say what could not be done as asked.</summary>
    internal List<string> Warnings => Shared.Warnings;

    /// <summary>Gets the entries of the document outline, in order.</summary>
    internal List<OutlineEntry> Outline { get; } = [];

    /// <summary>Gets or sets the values fields show on the page being laid out.</summary>
    internal FieldContext Fields { get; set; }

    /// <summary>Gets or sets the section being laid out, counted from 1.</summary>
    internal int SectionNumber { get; set; } = 1;

    /// <summary>Makes an environment for content that is not part of the structure, such as headers and footers.</summary>
    /// <returns>The environment, which makes no structure nodes, keeps its own notes and records no targets.</returns>
    internal LayoutEnv WithoutTags() => new(Document, Now, false, Shared, false) { Fields = Fields, SectionNumber = SectionNumber };

    /// <summary>Reports something that could not be done as asked.</summary>
    /// <param name="issue">What it is about.</param>
    /// <param name="severity">How serious it is.</param>
    /// <param name="message">The note in plain words.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Report(PdfComposeIssue issue, PdfComposeSeverity severity, string message) => Shared.Report(issue, severity, message, null, 0);

    /// <summary>Reports something that could not be done as asked about a block.</summary>
    /// <param name="issue">What it is about.</param>
    /// <param name="severity">How serious it is.</param>
    /// <param name="message">The note in plain words.</param>
    /// <param name="blockId">The id of the block, or <see langword="null"/>.</param>
    /// <param name="page">The page, or zero.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Report(PdfComposeIssue issue, PdfComposeSeverity severity, string message, string? blockId, int page) => Shared.Report(issue, severity, message, blockId, page);

    /// <summary>Gives out the name of a new outline destination.</summary>
    /// <returns>The name.</returns>
    internal string NextOutlineName()
    {
        _nextOutline++;
        return $"__outline{_nextOutline}";
    }

    /// <summary>Gives out the next number of a kind of caption.</summary>
    /// <param name="kind">The kind, such as Figure.</param>
    /// <param name="bySection">Whether the numbers start again in each section.</param>
    /// <returns>The number, counted from 1.</returns>
    internal int NextCaption(string kind, bool bySection)
    {
        var key = bySection ? $"{kind}\u0001{SectionNumber}" : kind;
        ref var last = ref CollectionsMarshal.GetValueRefOrAddDefault(_captions, key, out _);
        last++;
        return last;
    }

    /// <summary>Records a named target found in this pass.</summary>
    /// <param name="target">The target.</param>
    /// <returns><see langword="true"/> when the name was new; <see langword="false"/> when another target has it, which is reported.</returns>
    internal bool RegisterTarget(TargetInfo target)
    {
        if (!IsPrimary)
        {
            return false;
        }

        if (Shared.Current.Targets.TryAdd(target.Name, target))
        {
            return true;
        }

        var message = $"The name '{target.Name}' is used by more than one block, caption or bookmark; links go to the first.";
        Report(PdfComposeIssue.DuplicateTarget, PdfComposeSeverity.Error, message, target.Name, target.PageNumber);
        return false;
    }

    /// <summary>Looks up a named target as the pass before found it.</summary>
    /// <param name="name">The target's name.</param>
    /// <returns>The target, or <see langword="null"/> when the pass before did not find it or this is the first pass.</returns>
    internal TargetInfo? FindTarget(string name)
    {
        Shared.UsesForwardValues = true;
        return Shared.Previous is { } previous && previous.Targets.TryGetValue(name, out var target) ? target : null;
    }

    /// <summary>Makes a structure node when the document is tagged.</summary>
    /// <param name="type">The structure type.</param>
    /// <param name="parent">The parent node, or <see langword="null"/> for a child of the document.</param>
    /// <returns>The node, or <see langword="null"/> when the document is not tagged.</returns>
    internal StructNode? CreateNode(string type, StructNode? parent) => Tagged ? new(type, parent, PdfTagOptions.Default) : null;

    /// <summary>Makes a structure node with options when the document is tagged.</summary>
    /// <param name="type">The structure type.</param>
    /// <param name="parent">The parent node, or <see langword="null"/> for a child of the document.</param>
    /// <param name="options">What the element says besides its type.</param>
    /// <returns>The node, or <see langword="null"/> when the document is not tagged.</returns>
    internal StructNode? CreateNode(string type, StructNode? parent, PdfTagOptions options) => Tagged ? new(type, parent, options) : null;
}
