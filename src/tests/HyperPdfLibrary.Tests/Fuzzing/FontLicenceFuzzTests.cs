// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how embedding licence bits select refusal and subsetting independently.</summary>
public sealed class FontLicenceFuzzTests
{
    /// <summary>Restricted and bitmap-only flags refuse embedding; the no-subsetting flag only changes how an accepted face is embedded.</summary>
    [Test]
    public void LicenceBitsSelectIndependentPermissions() => Gen.Int.Sample(static flags =>
    {
        var restricted = (flags & 0x0F) == 0x02;
        var bitmap = (flags & 0x0200) != 0;
        return (FontLicence.Refusal(flags) is not null) == (restricted || bitmap) && FontLicence.CanSubset(flags) == ((flags & 0x0100) == 0);
    });
}
