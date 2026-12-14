// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Redaction;

/// <summary>Drops the /ToUnicode entries of codes that redaction removed and no text in the document uses any more.</summary>
internal static class ToUnicodePruner
{
    /// <summary>Prunes the maps of every font that lost codes.</summary>
    /// <param name="document">The document, after its pages were redacted.</param>
    /// <param name="tally">The counts and the removed codes.</param>
    /// <param name="cancellationToken">Checked once per page.</param>
    internal static void Run(PdfDocument document, RedactionTally tally, CancellationToken cancellationToken)
    {
        var unusedByMap = new Dictionary<PdfObjectId, HashSet<int>>();
        foreach (var (font, codes) in tally.RemovedCodes)
        {
            var id = font.GetRaw(KnownName.ToUnicode).AsReference();
            if (id.IsValid)
            {
                ref var unused = ref CollectionsMarshal.GetValueRefOrAddDefault(unusedByMap, id, out _);
                (unused ??= []).UnionWith(codes);
            }
        }

        if (unusedByMap.Count == 0)
        {
            return;
        }

        for (var page = 0; page < document.PageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PreserveUsedCodes(PdfPageContentReader.Read(document, page, cancellationToken), unusedByMap);
        }

        foreach (var (id, unused) in unusedByMap)
        {
            Prune(document.Objects, id, unused, tally);
        }
    }

    /// <summary>Retains codes still shown by any font sharing a map, including text inside forms.</summary>
    /// <param name="content">The content.</param>
    /// <param name="unusedByMap">Codes that may still be removed from each map.</param>
    private static void PreserveUsedCodes(PdfPageContent content, Dictionary<PdfObjectId, HashSet<int>> unusedByMap)
    {
        foreach (var item in content.Objects)
        {
            if (item is PdfTextObject { Font: { } font } text && unusedByMap.TryGetValue(font.Dictionary.GetRaw(KnownName.ToUnicode).AsReference(), out var unused))
            {
                foreach (var glyph in text.Glyphs)
                {
                    _ = unused.Remove(glyph.Code);
                }
            }
            else if (item is PdfFormObject form)
            {
                PreserveUsedCodes(form.GetContent(), unusedByMap);
            }
        }
    }

    /// <summary>Rewrites one font's /ToUnicode map.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="id">The map's object identifier.</param>
    /// <param name="unused">The codes to drop.</param>
    /// <param name="tally">Receives the count.</param>
    private static void Prune(PdfObjectStore store, PdfObjectId id, HashSet<int> unused, RedactionTally tally)
    {
        if (unused.Count == 0 || StoreReading.GetObject(store, id).AsStream() is not { } map)
        {
            return;
        }

        var rewritten = ToUnicodeWriter.Remove(map.DecodeToArray(), unused, out var dropped);
        if (rewritten is null)
        {
            return;
        }

        var dictionary = new PdfDictionary(store, 1);
        var compressed = default(PooledBuffer);
        try
        {
            FlateFilter.Encode(rewritten, ref compressed);
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
            StoreEditing.Replace(store, id, PdfValue.FromStream(new(dictionary, compressed.ToArray())));
        }
        finally
        {
            compressed.Dispose();
        }

        tally.ToUnicodeEntriesRemoved += dropped;
    }
}
