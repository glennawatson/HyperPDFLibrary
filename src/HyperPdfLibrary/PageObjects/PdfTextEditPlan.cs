// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.PageObjects;

/// <summary>
/// What a search edit would do to a page, made without changing it: every match, the glyphs it covers, and whether it would be
/// replaced or why not. Pass it to <see cref="PdfTextSearchEditing.Apply(PdfPageContent, PdfTextEditPlan)"/> to make the changes.
/// </summary>
[DebuggerDisplay("PdfTextEditPlan: {Matches.Count} matches")]
public sealed class PdfTextEditPlan
{
    /// <summary>Initializes a new instance of the <see cref="PdfTextEditPlan"/> class.</summary>
    /// <param name="content">The page content the plan was made for.</param>
    /// <param name="replacement">The new text.</param>
    /// <param name="options">The options.</param>
    /// <param name="matches">The matches.</param>
    /// <param name="notes">Notes on text the search could not reach.</param>
    internal PdfTextEditPlan(PdfPageContent content, string replacement, PdfTextEditOptions options, IReadOnlyList<PdfTextMatch> matches, IReadOnlyList<string> notes)
    {
        Content = content;
        Replacement = replacement;
        Options = options;
        Matches = matches;
        Notes = notes;
    }

    /// <summary>Gets the new text.</summary>
    public string Replacement { get; }

    /// <summary>Gets the matches, in reading order.</summary>
    public IReadOnlyList<PdfTextMatch> Matches { get; }

    /// <summary>Gets notes on text the search could not reach, such as text inside forms or glyphs without Unicode.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Gets the page content the plan was made for.</summary>
    internal PdfPageContent Content { get; }

    /// <summary>Gets the options.</summary>
    internal PdfTextEditOptions Options { get; }
}
