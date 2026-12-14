// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks default and nominal widths and the bounds on relative subroutine offsets.</summary>
public sealed class CffPrivateFuzzTests
{
    /// <summary>Widths survive unrelated operators while offsets must stay nonnegative and within the font data.</summary>
    [Test]
    public void PrivateDictionaryWidthsAndOffsets() => Gen.Byte.Sample(static width =>
    {
        var bytes = new CharstringWriter(false).Numbers(width).Op(0x14).Numbers(-width).Op(0x15).Numbers(1).Op(1).ToArray();
        var values = CffPrivate.Read(bytes, bytes.Length, 0);
        byte[] negative = [0x8A, 0x13];
        return FuzzInputs.Near(values.DefaultWidth, width) && FuzzInputs.Near(values.NominalWidth, -width) && values.Subrs.Count == 0 && CffPrivate.Read(bytes, 0, 0) == default
            && CffPrivate.RelativeOffset(bytes, 1, bytes.Length - 1) == bytes.Length
            && FuzzInputs.RejectsFormat(() => CffPrivate.Read(negative, negative.Length, 0))
            && FuzzInputs.RejectsFormat(() => CffPrivate.RelativeOffset(bytes, 0, -1))
            && FuzzInputs.RejectsFormat(() => CffPrivate.RelativeOffset(bytes, -1, 0))
            && FuzzInputs.RejectsFormat(() => CffPrivate.RelativeOffset(bytes, bytes.Length + 1, 0))
            && FuzzInputs.RejectsFormat(() => CffPrivate.RelativeOffset(bytes, 1, bytes.Length));
    });
}
