// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which Unicode assets composite fonts need and which Adobe collection supplies them.</summary>
public sealed class FontDataPrefetcherFuzzTests
{
    /// <summary>A waiting reader reuses a pending walk. A completed attempt that did not mark the page ready is retried.</summary>
    /// <param name="cancellationToken">Cancels this caller's wait.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ConcurrentReadersJoinThePendingWalk(CancellationToken cancellationToken) => Gen.Bool.SampleAsync(async cancelled =>
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var page = PdfDocumentPages.GetPage(document, 0);
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var state = new FontDataPreparation { Pending = source.Task };
        var waiting = FontDataPrefetcher.StartOrJoinAsync(document, page, state, cancellationToken);
        if (waiting.IsCompleted || state.Ready || !ReferenceEquals(source.Task, state.Pending))
        {
            return false;
        }

        if (cancelled)
        {
            source.SetCanceled(new(true));
            try
            {
                await waiting;
                return false;
            }
            catch (OperationCanceledException)
            {
                // This attempt had no cancelled owner, so the cancellation reaches its waiters.
            }
        }
        else
        {
            source.SetResult();
            await waiting;
        }

        await FontDataPrefetcher.StartOrJoinAsync(document, page, state, cancellationToken);
        var walk = state.Pending;
        await FontDataPrefetcher.StartOrJoinAsync(document, page, state, cancellationToken);
        return state.Ready && !ReferenceEquals(source.Task, walk) && ReferenceEquals(walk, state.Pending);
    });

    /// <summary>Nonembedded CJK fonts need fallback text; embedded fonts use their Unicode encoding or their explicit map first.</summary>
    /// <param name="cancellationToken">Cancels font data preparation.</param>
    [Test]
    public void UnicodeDemandReflectsTheFont(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        var font = new PdfDictionary(store);
        var embedded = FontDescriptor.Empty with { FontFile = new(new(store), [seed]) };
        foreach (var encoding in new[] { "Identity-H", "UniTest-UCS2-H", "UniTest-UTF16-H", "UniTest-UTF32-H" })
        {
            font.Set(KnownName.Encoding, PdfValue.FromName(store.Names.Intern(Encoding.ASCII.GetBytes(encoding))));
            if (FontDataPrefetcher.NeedsUnicode(font, CjkScript.None, FontDescriptor.Empty, cancellationToken)
                || !FontDataPrefetcher.NeedsUnicode(font, CjkScript.Korean, FontDescriptor.Empty, cancellationToken)
                || FontDataPrefetcher.NeedsUnicode(font, CjkScript.Korean, embedded, cancellationToken) != (encoding == "Identity-H"))
            {
                return false;
            }
        }

        font.Set(KnownName.Encoding, PdfValue.FromName(KnownName.IdentityV));
        font.Set(KnownName.ToUnicode, PdfValue.FromStream(new(new(store), "1 beginbfchar <01> <0041> endbfchar"u8.ToArray())));
        if (FontDataPrefetcher.NeedsUnicode(font, CjkScript.Japanese, embedded, cancellationToken))
        {
            return false;
        }

        font.Set(KnownName.ToUnicode, default);
        font.Set(KnownName.Encoding, default);
        return !FontDataPrefetcher.NeedsUnicode(font, CjkScript.Japanese, embedded, cancellationToken);
    });

    /// <summary>Embedded encodings, including ones referring to a base map, fall back to the descendant's ordering.</summary>
    /// <param name="cancellationToken">Cancels font data preparation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task DescendantOrderingProvidesCollection(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var store = FixTestHelpers.Store();
        var font = new PdfDictionary(store);
        var descendant = new PdfDictionary(store);
        var info = new PdfDictionary(store);
        var resources = new PdfFontResources(PdfFontDataMode.Offline, null);
        var damaged = new PdfDictionary(store);
        await using var broken = new InvalidDataReadStream([seed]);
        using var file = new StreamPdfByteSource(broken);
        damaged.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
        PdfValue[] encodings =
        [
            default, PdfValue.FromName(KnownName.IdentityH), PdfValue.FromName(store.Names.Intern($"Unknown{seed}")), PdfValue.FromStream(new(new(store), [])),
            PdfValue.FromStream(new(new(store), file, 0, 1, default, false)),
            PdfValue.FromStream(new(new(store), "/Identity-H usecmap"u8.ToArray())), PdfValue.FromStream(new(damaged, [seed])),
        ];
        await FontDataPrefetcher.PrepareFontAsync(font, cancellationToken);
        font.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type0));
        await FontDataPrefetcher.PrepareFontAsync(font, resources, cancellationToken);
        font.Set(KnownName.DescendantFonts, FixTestHelpers.Array(PdfValue.FromInteger(seed)));
        await FontDataPrefetcher.PrepareFontAsync(font, resources, cancellationToken);
        font.Set(KnownName.DescendantFonts, FixTestHelpers.Array(PdfValue.FromDictionary(descendant)));
        await FontDataPrefetcher.PrepareFontAsync(font, resources, cancellationToken);
        descendant.Set(KnownName.CIDSystemInfo, PdfValue.FromDictionary(info));
        foreach (var order in new[] { "Japan1", "GB1", "CNS1", "Korea1", "Unknown" })
        {
            var expected = order switch
            {
                "Japan1" => CjkScript.Japanese,
                "GB1" => CjkScript.SimplifiedChinese,
                "CNS1" => CjkScript.TraditionalChinese,
                "Korea1" => CjkScript.Korean,
                _ => CjkScript.None,
            };
            info.Set(KnownName.Ordering, PdfValue.FromString(Encoding.ASCII.GetBytes(order)));
            foreach (var encoding in encodings)
            {
                font.Set(KnownName.Encoding, encoding);
                if (await FontDataPrefetcher.PrepareEncodingAsync(resources, font, descendant, cancellationToken) != expected)
                {
                    return false;
                }
            }

            await FontDataPrefetcher.PrepareFontAsync(font, resources, cancellationToken);
        }

        return true;
    });
}
