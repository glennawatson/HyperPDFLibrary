// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a simple or composite font derives its bold flag.</summary>
public sealed class FontStyleFuzzTests
{
    /// <summary>Any one of the name, weight and descriptor flag can request bold.</summary>
    [Test]
    public void BoldSourcesAreIndependent() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (delta, boldName, force) =>
    {
        var flags = force ? FontFlags.ForceBold : FontFlags.Nonsymbolic;
        var name = boldName ? "Courier-Bold" : "Courier";
        const int threshold = ParsedFontName.SemiBoldWeight;
        return FontStyle.IsBold(flags, threshold + delta, name) && FontStyle.IsBold(flags, threshold - delta - 1, name) == (force || boldName);
    });
}
