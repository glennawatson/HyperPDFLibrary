// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the collection information written into a composite font's descendant.</summary>
public sealed class EmbeddedFontWriterFuzzTests
{
    /// <summary>A non-Identity registry and ordering retain their spelling and supplement number.</summary>
    [Test]
    public void CollectionIdentifiersRoundTrip() => Gen.Byte.Sample(static seed =>
    {
        using var store = FixTestHelpers.Store();
        var parts = new EmbeddedFontParts("CollectionFont", EmbeddedProgramKind.TrueType, [], default, [0], [0]) { Registry = $"Registry{seed}", Ordering = $"Ordering{seed}", Supplement = seed };
        var composite = EmbeddedFontWriter.Write(new PdfObjectStoreSink(store), parts);
        var info = composite.GetArray(KnownName.DescendantFonts)!.GetDictionary(0)!.GetDictionary(KnownName.CIDSystemInfo)!;
        return info.GetText(KnownName.Registry) == parts.Registry && info.GetText(KnownName.Ordering) == parts.Ordering && info.GetInt32(KnownName.Supplement) == seed;
    });
}
