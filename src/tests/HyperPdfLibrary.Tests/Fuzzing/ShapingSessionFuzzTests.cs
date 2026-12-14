// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership of pooled shaping sessions on overlapping runs.</summary>
public sealed class ShapingSessionFuzzTests
{
    /// <summary>Only one returned session is retained and an oversized glyph buffer is released instead of being pooled.</summary>
    [Test]
    public void WonSlotIsNotReplaced() => Gen.Byte.Sample(static seed =>
    {
        ShapingSession? spare = null;
        var first = ShapingSession.Rent(ref spare);
        var second = ShapingSession.Rent(ref spare);
        first.Return(ref spare);
        second.Return(ref spare);
        var taken = ShapingSession.Rent(ref spare);
        taken.Buffer.Clear(0x1001 + seed);
        taken.Return(ref spare);
        return ReferenceEquals(taken, first) && spare is null;
    });
}
