// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Comparison;

/// <summary>
/// Compares two documents: pairs their pages in order by shared words, so inserted, deleted and moved pages are found without
/// marking every later page changed; finds the runs of words that differ on paired pages, with their rectangles on both; and,
/// given renderers, finds where the rendered pages differ beyond an antialiasing tolerance. Document information differences
/// are listed on their own. The documents are only read, and the same documents and options always give the same result.
/// </summary>
public static class PdfDocumentComparison
{
    /// <summary>Compares two documents.</summary>
    /// <param name="before">The first document.</param>
    /// <param name="after">The second document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the comparison between and within pages.</param>
    /// <returns>The differences.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="before"/> or <paramref name="after"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async ValueTask<PdfComparisonResult> CompareAsync(PdfDocument before, PdfDocument after, PdfCompareOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var settings = options ?? PdfCompareOptions.Default;
        var first = await ReadAsync(before, cancellationToken).ConfigureAwait(false);
        var second = await ReadAsync(after, cancellationToken).ConfigureAwait(false);
        var pages = new List<PdfPageComparison>();
        foreach (var (b, a, similarity, moved) in PageAlignment.Align(first, second, settings.PageMatchThreshold, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            pages.Add(b < 0 || a < 0
                ? new(b, a, b < 0 ? PdfPageChangeKind.Inserted : PdfPageChangeKind.Deleted, 0F, [], false, [], 0)
                : await ComparePairAsync((before, b, first[b]), (after, a, second[a]), similarity, moved, settings, cancellationToken).ConfigureAwait(false));
        }

        return new(pages, CompareInfo(PdfDocumentMetadata.GetInfo(before), PdfDocumentMetadata.GetInfo(after)));
    }

    /// <summary>Reads every page's words.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The pages' words.</returns>
    private static async ValueTask<List<PageWords>> ReadAsync(PdfDocument document, CancellationToken cancellationToken)
    {
        var pages = new List<PageWords>(document.PageCount);
        for (var i = 0; i < document.PageCount; i++)
        {
            var text = await PdfDocumentText.GetTextPageAsync(document, i, cancellationToken).ConfigureAwait(false);
            pages.Add(new(text, PdfDocumentPages.GetPage(document, i).Rotation));
        }

        return pages;
    }

    /// <summary>Compares a pair of pages.</summary>
    /// <param name="before">The first page.</param>
    /// <param name="after">The second page.</param>
    /// <param name="similarity">The share of words they share.</param>
    /// <param name="moved">Whether the page moved.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The comparison.</returns>
    private static async ValueTask<PdfPageComparison> ComparePairAsync(
        (PdfDocument Document, int Index, PageWords Words) before,
        (PdfDocument Document, int Index, PageWords Words) after,
        float similarity,
        bool moved,
        PdfCompareOptions options,
        CancellationToken cancellationToken)
    {
        var changes = WordDiff.Compare(before.Words, after.Words);
        var rotated = before.Words.Rotation != after.Words.Rotation;
        List<PdfViewerRect> regions = [];
        var changed = 0;
        if (options.BeforeRenderer is not null && options.AfterRenderer is not null)
        {
            (regions, changed) = await PixelDiff.CompareAsync((before.Document, before.Index), (after.Document, after.Index), options, cancellationToken).ConfigureAwait(false);
        }

        var kind = changes.Count > 0 || rotated || changed > 0 ? PdfPageChangeKind.Changed : PdfPageChangeKind.Unchanged;
        return new(before.Index, after.Index, moved ? PdfPageChangeKind.Moved : kind, similarity, changes, rotated, regions, changed);
    }

    /// <summary>Lists the document information fields that differ.</summary>
    /// <param name="before">The first document's information.</param>
    /// <param name="after">The second document's information.</param>
    /// <returns>The differences.</returns>
    private static List<PdfMetadataChange> CompareInfo(PdfDocumentInfo before, PdfDocumentInfo after)
    {
        var changes = new List<PdfMetadataChange>();
        Add(changes, nameof(PdfDocumentInfo.Title), before.Title, after.Title);
        Add(changes, nameof(PdfDocumentInfo.Author), before.Author, after.Author);
        Add(changes, nameof(PdfDocumentInfo.Subject), before.Subject, after.Subject);
        Add(changes, nameof(PdfDocumentInfo.Keywords), before.Keywords, after.Keywords);
        Add(changes, nameof(PdfDocumentInfo.Creator), before.Creator, after.Creator);
        Add(changes, nameof(PdfDocumentInfo.Producer), before.Producer, after.Producer);
        Add(changes, nameof(PdfDocumentInfo.Created), Date(before.Created), Date(after.Created));
        Add(changes, nameof(PdfDocumentInfo.Modified), Date(before.Modified), Date(after.Modified));
        return changes;
    }

    /// <summary>Writes a date the same way for both documents.</summary>
    /// <param name="date">The date, or <see langword="null"/>.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string? Date(DateTimeOffset? date) => date?.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>Adds a field when its values differ.</summary>
    /// <param name="changes">Receives the change.</param>
    /// <param name="field">The field.</param>
    /// <param name="before">The first value.</param>
    /// <param name="after">The second value.</param>
    private static void Add(List<PdfMetadataChange> changes, string field, string? before, string? after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            changes.Add(new(field, before, after));
        }
    }
}
