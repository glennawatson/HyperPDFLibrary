// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks interleaved plain, static and adaptive fields against the independent test writer.</summary>
public sealed class U3dBitReaderFuzzTests
{
    /// <summary>The small static context used between adaptive values.</summary>
    private const uint Range = 7;

    /// <summary>Alternating encodings preserve every value and do not change the meaning of a following raw field.</summary>
    [Test]
    public void ReadsInterleavedContexts() =>
        Gen.Select(Gen.Bool, Gen.Byte.Array[1, FuzzInputs.MaximumTokens], Gen.Int).Sample(static (plain, values, tail) =>
        {
            var text = new string('ß', values.Length);
            var writer = new U3dValueWriter(plain).String(text);
            foreach (var value in values)
            {
                _ = writer.Adaptive(U3dContexts.Shading, value).Ranged(Range, value % Range);
            }

            var reader = new U3dBitReader(writer.I32(tail).ToArray(), plain ? null : new());
            if (reader.ReadString() != text)
            {
                return false;
            }

            foreach (var value in values)
            {
                if (reader.ReadCompressedU32(U3dContexts.Shading) != value || reader.ReadCompressedU32(U3dContexts.Range(Range)) != value % Range)
                {
                    return false;
                }
            }

            return reader.ReadI32() == tail && !reader.Failed && U3dContexts.Range(uint.MaxValue) == U3dContexts.StaticLimit;
        });

    /// <summary>Reading an empty range or a short word marks the block as failed and never yields data on subsequent reads.</summary>
    [Test]
    public void FailureSticksAcrossFields() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var reader = new U3dBitReader(bytes, new());
            if (reader.ReadCompressedU32(U3dContexts.Range(0)) != 0 || !reader.Failed || reader.ReadU8() != 0 || reader.RemainingBytes != 0)
            {
                return false;
            }

            for (var end = 0; end < Math.Min(bytes.Length, sizeof(uint)); end++)
            {
                var shortReader = new U3dBitReader(bytes.AsSpan(0, end), new());
                if (shortReader.ReadU32() != 0 || !shortReader.Failed)
                {
                    return false;
                }
            }

            var plain = new U3dBitReader(bytes, null);
            plain.Fail();
            return plain.Failed && plain.ReadCompressedU32(U3dContexts.StaticLimit) == 0;
        });
}
