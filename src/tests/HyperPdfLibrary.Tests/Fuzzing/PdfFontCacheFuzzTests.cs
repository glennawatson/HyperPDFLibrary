// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks document-local font, rich text and appearance caching across reuse and invalidation.</summary>
public sealed class PdfFontCacheFuzzTests
{
    /// <summary>Font aliases retain their resource names and cached objects are released by Clear.</summary>
    [Test]
    public void FontAndAppearanceLifetimes() => Gen.Byte.Sample(static seed =>
    {
        using var store = FixTestHelpers.Store();
        var dictionary = new PdfDictionary(store);
        var resources = new PdfFontResources();
        var cache = new PdfFontCache(d => new Type3Font(d, resources));
        cache.Clear();
        var font = cache.Get(dictionary)!;
        var name = $"F{seed:x2}";
        var standard = cache.GetStandardFormFont(store, StandardFont.Helvetica, name, false);
        var alias = cache.GetStandardFormFont(store, StandardFont.Helvetica, $"{name}x", false);
        var slot = standard;
        var sameName = FormFont.MakeStandard(store, StandardFont.Helvetica, name, false, cache);
        if (!ReferenceEquals(standard, PdfFontCache.PublishStandardFont(ref slot, sameName)))
        {
            return false;
        }

        var metrics = StandardFonts.Get(StandardFont.Helvetica);
        var widths = cache.GetStandardWidths(metrics);
        var first = cache.GetAppearanceResources(store, [standard], default);
        var map = cache.GetCodeMap(font, store.Names);
        if (standard.Name != name || alias.Name == name || !ReferenceEquals(widths, cache.GetStandardWidths(metrics))
            || !ReferenceEquals(first, cache.GetAppearanceResources(store, [standard], default))
            || ReferenceEquals(first, cache.GetAppearanceResources(store, [alias], default)) || !ReferenceEquals(map, cache.GetCodeMap(font, store.Names)))
        {
            return false;
        }

        var many = Enumerable.Repeat(standard, byte.MaxValue).ToArray();
        if (ReferenceEquals(cache.GetAppearanceResources(store, many, default), cache.GetAppearanceResources(store, many, default)))
        {
            return false;
        }

        dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type1));
        dictionary.Set(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern("Helvetica"u8)));
        var request = new FormFontRequest(store, store.Names.Intern(name), PdfValue.FromDictionary(dictionary), cache);
        var field = cache.GetFormFont(dictionary, request);
        if (field?.Name != name || !ReferenceEquals(field, cache.GetFormFont(dictionary, request)))
        {
            return false;
        }

        using var layout = cache.RentRichBlock(seed + 1);
        using var codes = cache.RentFormCodes();
        cache.Clear();
        return !ReferenceEquals(font, cache.Get(dictionary)) && !ReferenceEquals(widths, cache.GetStandardWidths(metrics))
            && !ReferenceEquals(field, cache.GetFormFont(dictionary, request)) && !ReferenceEquals(standard, cache.GetStandardFormFont(store, StandardFont.Helvetica, name, false));
    });

    /// <summary>Only bounded rich text is retained, and neither a different style nor clearing the cache can return an old snapshot.</summary>
    [Test]
    public void RichTextBoundsAndKeys() => Gen.Byte.Sample(static seed =>
    {
        const int bytesLimit = 64 * 1024;
        const int itemsLimit = 4096;
        var cache = new PdfFontCache(null);
        RichText parsed = default;
        RichText copied = default;
        try
        {
            byte[] source = [seed];
            byte[] different = [(byte)~seed];
            if (cache.TryReadRichText(source, [], ref copied))
            {
                return false;
            }

            parsed.GetCharSpace(1)[0] = (char)seed;
            parsed.CommitChars(1);
            cache.KeepRichText(source, [], ref parsed);
            if (!cache.TryReadRichText(source, [], ref copied) || copied.CharCount != 1 || cache.TryReadRichText(source, different, ref copied))
            {
                return false;
            }

            cache.Clear();
            var large = new byte[bytesLimit + 1];
            cache.KeepRichText(large, [], ref parsed);
            cache.KeepRichText(source, large, ref parsed);
            if (cache.TryReadRichText(large, [], ref copied) || cache.TryReadRichText(source, large, ref copied))
            {
                return false;
            }

            for (var i = 0; i <= itemsLimit; i++)
            {
                parsed.AddParagraph(default);
            }

            cache.KeepRichText(source, [], ref parsed);
            for (var i = 0; i <= itemsLimit; i++)
            {
                parsed.AddRun(default);
            }

            cache.KeepRichText(source, [], ref parsed);
            parsed.GetCharSpace(bytesLimit).Clear();
            parsed.CommitChars(bytesLimit);
            cache.KeepRichText(source, [], ref parsed);
            return !cache.TryReadRichText(source, [], ref copied);
        }
        finally
        {
            copied.Dispose();
            parsed.Dispose();
        }
    });

    /// <summary>A damaged font is a cache miss, whereas cancellation from the selected font reader must reach its caller.</summary>
    [Test]
    public void FontReaderErrors() => Gen.Byte.Sample(static seed =>
    {
        var dictionary = new PdfDictionary(null);
        var message = $"Font {seed}";
        Exception[] damaged = [new InvalidDataException(message), new PdfException(message), new ArgumentException(message), new InvalidOperationException(message),
            new NotSupportedException(message), new FormatException(message)];
        var missing = new PdfFont[seed];
        var pastEnd = new PdfFontCache(_ => missing[seed]);
        if (new PdfFontCache(null).Get(dictionary) is not null || pastEnd.Get(dictionary) is not null
            || Array.Exists(damaged, e => new PdfFontCache(_ => throw e).Get(dictionary) is not null))
        {
            return false;
        }

        try
        {
            _ = new PdfFontCache(_ => throw new OperationCanceledException(message)).Get(dictionary);
            return false;
        }
        catch (OperationCanceledException ex)
        {
            return ex.Message == message;
        }
    });
}
