// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks composite font loading with embedded or missing parts.</summary>
public sealed class CompositeFontLoaderFuzzTests
{
    /// <summary>An unreadable encoding prevents loading. An unreadable glyph map falls back to the CID as the glyph number.</summary>
    /// <param name="cancellationToken">Cancels stream decoding.</param>
    [Test]
    public void BoundedStreamsKeepTheFallbackLocal(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        store.Context = new(null, null, true, false, 1, cancellationToken);
        var unreadable = PdfValue.FromStream(new(new(store), [seed, seed]));
        var descriptor = new PdfDictionary(null);
        descriptor.Add(KnownName.FontFile2, PdfValue.FromStream(new(new(null), TestFont.Create())));
        var cid = FixTestHelpers.Dictionary(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        cid.Add(KnownName.CIDToGIDMap, unreadable);
        var parent = FixTestHelpers.Dictionary(KnownName.DescendantFonts, FixTestHelpers.Array(PdfValue.FromDictionary(cid)));
        parent.Add(KnownName.Encoding, unreadable);
        if (CompositeFontLoader.Load(parent, cancellationToken) is not null)
        {
            return false;
        }

        parent.Set(KnownName.Encoding, PdfValue.FromStream(new(new(null), "/Identity-V usecmap"u8.ToArray())));
        var font = CompositeFontLoader.Load(parent, cancellationToken);
        return font is not null && !font.Source.IsSubstitute && font.GetGlyph(seed) == seed && FuzzInputs.Near(font.GetWidth(seed), 1);
    });

    /// <summary>An unembedded CID font selects a substitute and keeps the descriptor's metrics.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void SubstitutePreservesDescriptorMetrics(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        const float units = 1000F;
        var descriptor = FixTestHelpers.Dictionary(KnownName.Ascent, PdfValue.FromInteger(seed + 1));
        descriptor.Add(KnownName.Descent, PdfValue.FromInteger(-seed - 1));
        var cid = FixTestHelpers.Dictionary(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        var parent = FixTestHelpers.Dictionary(KnownName.DescendantFonts, FixTestHelpers.Array(PdfValue.FromDictionary(cid)));
        parent.Add(KnownName.Encoding, PdfValue.FromName(KnownName.IdentityH));
        var font = CompositeFontLoader.Load(parent, new(), cancellationToken);
        return font is { Source.IsSubstitute: true } && FuzzInputs.Near(font.Ascent, (seed + 1) / units) && FuzzInputs.Near(font.Descent, (-seed - 1) / units);
    });
}
