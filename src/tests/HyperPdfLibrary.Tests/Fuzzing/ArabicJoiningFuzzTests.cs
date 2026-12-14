// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Arabic joining over generated word lengths and word boundaries.</summary>
public sealed class ArabicJoiningFuzzTests
{
    /// <summary>Joining marks and controls either preserve, force or prevent a connection across them.</summary>
    [Test]
    public void MarksAndControlsHaveDistinctJoiningTypes() => Gen.Byte.Sample(static seed =>
    {
        int[] dual = [0x0628, 0x0750, 0x1807, 0x1820, 0x1878, 0x1887, 0x18A8, 0x18AA];
        int[] none = [0x0621, 0x0660, 0x1800, 0x1808, 0x180E, 0x1879, 0x18AB, 0x18AF, 0x200C, 'a'];
        int[] causing = [0x0640, 0x180A, 0x200D];
        int[] right = [0x0627, 0x0759];
        var a = dual[seed % dual.Length];
        var c = causing[seed % causing.Length];
        var masks = new uint[sizeof(uint)];
        ArabicJoining.AssignForms([a, 0x064E, c, right[seed % right.Length]], masks);
        return masks is [ShapeMasks.Initial, 0, ShapeMasks.Medial, ShapeMasks.Final]
            && Array.TrueForAll(none, static cp => ArabicJoining.TypeOf(cp) == JoiningType.None)
            && Array.TrueForAll(dual, static cp => ArabicJoining.TypeOf(cp) == JoiningType.Dual);
    });

    /// <summary>The interior behs take medial forms, and an alef ends the join. A non-joiner prevents a join across words.</summary>
    [Test]
    public void WordFormsFollowNeighbours() => Gen.Byte.Sample(static seed =>
    {
        const int maxWord = 16;
        var length = 1 + (seed % maxWord);
        var word = new string('ب', length);
        var medial = new string('M', length - 1);
        var fixture = ArabicShapingTests.Fixture();
        var joined = fixture.Shape($"{word}ا", PdfShapingOptions.Default with { Language = "ar", Script = "Arab" });
        var separated = fixture.Shape($"{word}ا\u200Cلا");
        if (!joined.RightToLeft || joined.Letters != $"e{medial}I" || separated.Letters != $"Qe{medial}I")
        {
            return false;
        }

        for (var i = 0; i < joined.Glyphs.Length; i++)
        {
            if (joined.Glyphs[i].Cluster != length - i)
            {
                return false;
            }
        }

        return true;
    });
}
