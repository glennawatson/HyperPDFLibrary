// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ICC transform sharing and rejection of malformed profiles or component counts.</summary>
public sealed class IccProfileCacheFuzzTests
{
    /// <summary>A valid profile with excessive trailing data must not enter the recent-profile cache.</summary>
    [Test]
    public void OversizedProfileIsRejected() => Gen.Byte.Sample(
        static padding =>
    {
        const int maximumBytes = 32 * 1024 * 1024;
        var valid = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1)));
        var tooLarge = new byte[maximumBytes + 1 + padding];
        valid.CopyTo(tooLarge, 0);
        var cache = new IccProfileCache();
        return cache.Get(new(new(null), tooLarge), 1) is null && cache.Get(new(new(null), valid), 1) is not null;
    },
        iter: 1);

    /// <summary>A read error is cached as unsupported even when the stream's store has no document context.</summary>
    [Test]
    public void StreamFailureIsNotAProfile() => Gen.Byte.Sample(static seed =>
    {
        using var damaged = new InvalidDataReadStream([seed]);
        using var file = new StreamPdfByteSource(damaged);
        using var store = FixTestHelpers.Store();
        var stream = new PdfStream(new(store), file, 0, 1, default, false);
        var context = store.Context;
        try
        {
            store.Context = null;
            return IccProfileCache.Resolve(stream, 1) is null && ReferenceEquals(stream.CachedIccProfile, IccTransform.Unsupported);
        }
        finally
        {
            store.Context = context;
        }
    });

    /// <summary>Separate streams share a cached transform only when the profile bytes match.</summary>
    [Test]
    public void CachedProfilesMatchContentAndCount() => Gen.Byte.Sample(static seed =>
    {
        var bytes = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1 + (seed / (double)byte.MaxValue))));
        var cache = new IccProfileCache();
        var first = new PdfStream(new(null), bytes);
        var second = new PdfStream(new(null), bytes.ToArray());
        var detached = new PdfStream(new(null), bytes);
        var shared = cache.Get(first, 1);
        var invalid = new PdfStream(new(null), [seed]);
        return shared is { Components: 1 } && ReferenceEquals(cache.Get(second, 1), shared)
            && ReferenceEquals(IccProfileCache.ReadUnowned(first, 1), shared) && IccProfileCache.ReadUnowned(first, sizeof(ushort)) is null
            && IccProfileCache.Resolve(detached, 1) is { Components: 1 } && IccProfileCache.Resolve(invalid, 1) is null
            && IccProfileCache.Resolve(invalid, -1) is null;
    });
}
