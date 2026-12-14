// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks image decode lookup tables when a colour component cannot vary.</summary>
public sealed class SampleLookupFuzzTests
{
    /// <summary>A zero-width destination range maps every source sample to zero and is not an identity conversion.</summary>
    [Test]
    public void ConstantDestinationHasOneValue() => Gen.Byte.Sample(static level =>
    {
        float[] target = [level, level];
        float[] decode = [0, 1];
        var lookup = new byte[byte.MaxValue + 1];
        lookup.AsSpan().Fill(byte.MaxValue);
        return !SampleLookup.IsIdentity(decode, target, 1) && !SampleLookup.Build(lookup, 0x08, 1, decode, target) && !lookup.AsSpan().ContainsAnyExcept((byte)0);
    });
}
