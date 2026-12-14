// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the encoded lengths for both fixed-size Edwards curves.</summary>
public sealed class EdDsaFuzzTests
{
    /// <summary>All field elements are below the prime, and the extra octet of an Ed448 key contains only its sign bit.</summary>
    [Test]
    public void RejectsOutOfFieldCoordinates() =>
        Gen.Bool.Sample(static odd =>
        {
            foreach (var curve in new[] { EdwardsCurve.Ed25519, EdwardsCurve.Ed448 })
            {
                var point = new ulong[EdwardsPoint.Length(curve.Field.Limbs)];
                var encoded = new byte[curve.KeyLength];
                encoded.AsSpan().Fill(byte.MaxValue);
                encoded[^1] = odd ? byte.MaxValue : (byte)0x7F;
                if (EdDsa.TryDecode(curve, encoded, point))
                {
                    return false;
                }

                if (!curve.UsesShake)
                {
                    continue;
                }

                encoded[^1] = odd ? (byte)0x80 : (byte)0;
                if (EdDsa.TryDecode(curve, encoded, point))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A point is always exactly one key wide; missing or extra leading zeroes are not alternate encodings.</summary>
    [Test]
    public void PointLengthIsFixedByCurve() =>
        Gen.Byte.Sample(static value =>
        {
            foreach (var curve in new[] { EdwardsCurve.Ed25519, EdwardsCurve.Ed448 })
            {
                var point = new ulong[EdwardsPoint.Length(curve.Field.Limbs)];
                var encoded = new byte[curve.KeyLength];
                encoded[0] = value;
                if (EdDsa.TryDecode(curve, [], point) || EdDsa.TryDecode(curve, encoded.AsSpan(1), point)
                    || EdDsa.TryDecode(curve, [.. encoded, 0], point)
                    || EdDsa.Verify(curve, [], encoded, []) || EdDsa.Verify(curve, encoded, encoded, []))
                {
                    return false;
                }
            }

            return true;
        });
}
