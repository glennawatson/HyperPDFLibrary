// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which named font wins in a nested resource dictionary.</summary>
public sealed class FontResourceScopeFuzzTests
{
    /// <summary>Empty scopes inherit a resource; a local entry shadows it without replacing the parent's value.</summary>
    [Test]
    public void NestedLookupUsesNearestValue() => Gen.Byte.Sample(static seed =>
    {
        var fonts = FixTestHelpers.Dictionary(KnownName.BaseFont, PdfValue.FromInteger(seed));
        var parent = new FontResourceScope(FixTestHelpers.Dictionary(KnownName.Font, PdfValue.FromDictionary(fonts)), null);
        var scope = new FontResourceScope(null, new(new(null), parent));
        var local = FixTestHelpers.Dictionary(KnownName.BaseFont, PdfValue.FromInteger(seed + 1));
        var inner = new FontResourceScope(FixTestHelpers.Dictionary(KnownName.Font, PdfValue.FromDictionary(local)), scope);
        return inner.Depth == sizeof(uint) && inner.Find(KnownName.Font, KnownName.BaseFont).AsInteger() == seed + 1
            && scope.Find(KnownName.Font, KnownName.BaseFont).AsInteger() == seed && scope.Find(KnownName.Font, KnownName.Type).IsNull;
    });
}
