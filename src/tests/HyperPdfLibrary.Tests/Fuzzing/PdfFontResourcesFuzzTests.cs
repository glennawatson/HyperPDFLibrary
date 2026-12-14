// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks resource sharing for attached and detached font dictionaries.</summary>
public sealed class PdfFontResourcesFuzzTests
{
    /// <summary>A store and its dictionary share one selected service. Detached resources do not share downloads or matchers.</summary>
    /// <param name="cancellationToken">Cancels document access.</param>
    [Test]
    public void DetachedResourcesHaveSeparateState(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        store.Context = new(null, null, cancellationToken);
        var dictionary = new PdfDictionary(store);
        var selected = PdfFontResources.For(store);
        if (!ReferenceEquals(selected, PdfFontResources.For(dictionary)))
        {
            return false;
        }

        var context = store.Context;
        try
        {
            store.Context = null;
            var detached = PdfFontResources.For(store);
            detached.CloseDownloadClient();
            if (detached.Generation != 0 || ReferenceEquals(detached, PdfFontResources.For(dictionary)))
            {
                return false;
            }

            var matcher = detached.DetachedMatcher;
            detached.Data.Advance();
            _ = detached.Data.Missing.TryAdd($"Font{seed}", true);
            return detached.Generation == 1 && detached.GetMissing() is [var item] && item == $"Font{seed}" && ReferenceEquals(matcher, detached.DetachedMatcher);
        }
        finally
        {
            store.Context = context;
        }
    });
}
