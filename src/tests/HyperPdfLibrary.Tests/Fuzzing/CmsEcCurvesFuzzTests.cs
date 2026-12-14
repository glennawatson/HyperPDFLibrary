// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named-curve identifiers, field sizes and the digest choices permitted for each curve.</summary>
public sealed class CmsEcCurvesFuzzTests
{
    /// <summary>The width of the small NIST and Brainpool curves.</summary>
    private const int Small = 256;

    /// <summary>The width of the medium NIST and Brainpool curves.</summary>
    private const int Medium = 384;

    /// <summary>The width of the largest Brainpool curve.</summary>
    private const int Large = 512;

    /// <summary>The width of the largest NIST curve.</summary>
    private const int LargeNist = 521;

    /// <summary>The six named curves and their permitted SHA-2 and SHA-3 digest widths.</summary>
    private static readonly Curve[] Named =
    [
        new("1.2.840.10045.3.1.7", CmsEcCurve.P256, Small, [Small]),
        new("1.3.132.0.34", CmsEcCurve.P384, Medium, [Medium]),
        new("1.3.132.0.35", CmsEcCurve.P521, LargeNist, [Large]),
        new("1.3.36.3.3.2.8.1.1.7", CmsEcCurve.BrainpoolP256r1, Small, [Small, Medium, Large]),
        new("1.3.36.3.3.2.8.1.1.11", CmsEcCurve.BrainpoolP384r1, Medium, [Medium, Large]),
        new("1.3.36.3.3.2.8.1.1.13", CmsEcCurve.BrainpoolP512r1, Large, [Large]),
    ];

    /// <summary>The dotted OID and DER encoding select the same curve and allowed digest widths.</summary>
    [Test]
    public void CurveMappingsAgree() =>
        Gen.Select(Gen.OneOf(Named), Gen.Enum<CmsDigestAlgorithm>()).Sample(static (curve, digest) =>
        {
            var encoding = EncodeOid(curve.Oid);
            var width = digest switch
            {
                CmsDigestAlgorithm.Sha256 or CmsDigestAlgorithm.Sha3_256 => Small,
                CmsDigestAlgorithm.Sha384 or CmsDigestAlgorithm.Sha3_384 => Medium,
                CmsDigestAlgorithm.Sha512 or CmsDigestAlgorithm.Sha3_512 => Large,
                _ => 0,
            };
            var allowed = digest == CmsDigestAlgorithm.Shake256 || curve.Allowed.Contains(width);
            var available = CmsEcCurves.IsSupported(curve.Id) ? CmsSignatureStatus.Valid : CmsSignatureStatus.Unsupported;
            var status = allowed ? available : CmsSignatureStatus.CurveDigestNotAllowed;
            return CmsDer.TryReadChild(encoding, Asn1Tag.ObjectIdentifier, out var contents) && CmsEcCurves.FromEncoded(contents) == curve.Id
                && CmsEcCurves.Oid(curve.Id) == curve.Oid
                && CmsEcCurves.FieldBits(curve.Id) == curve.Bits && CmsEcCurves.Allows(curve.Id, digest) == allowed
                && CmsEcRules.CheckCurveSigner(encoding, digest) == status;
        });

    /// <summary>Other arcs in the Brainpool family and unrelated families do not acquire a curve or a permitted digest.</summary>
    [Test]
    public void OtherCurvesHaveNoPermittedAlgorithm() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<CmsDigestAlgorithm>()).Sample(static (arc, brainpool, digest) =>
        {
            var oid = string.Create(CultureInfo.InvariantCulture, $"{(brainpool ? "1.3.36.3.3.2.8.1.1" : "1.3.36.3.3.2.7.1.1")}.{arc}");
            var expected = Array.Find(Named, c => c.Oid == oid)?.Id ?? CmsEcCurve.Other;
            var encoding = EncodeOid(oid);
            return CmsDer.TryReadChild(encoding, Asn1Tag.ObjectIdentifier, out var contents) && CmsEcCurves.FromEncoded(contents) == expected
                && CmsEcCurves.Oid(CmsEcCurve.Other).Length == 0 && CmsEcCurves.FieldBits(CmsEcCurve.Other) == 0
                && !CmsEcCurves.Allows(CmsEcCurve.Other, digest) && !CmsEcCurves.IsSupported(CmsEcCurve.Other);
        });

    /// <summary>A private OID with no platform curve records a different cache state from NIST P-256.</summary>
    [Test]
    public void UnsupportedCurveIsRemembered() =>
        Gen.UInt.Sample(static arc =>
        {
            var known = 0;
            var unlisted = 0;
            var oid = string.Create(CultureInfo.InvariantCulture, $"1.3.6.1.4.1.32473.{arc}");
            return CmsEcCurves.CachePlatformSupport(Named[0].Oid, ref known)
                && !CmsEcCurves.CachePlatformSupport(oid, ref unlisted) && unlisted != 0 && unlisted != known;
        });

    /// <summary>Platform and cryptography rejections mean unsupported; unrelated failures must propagate.</summary>
    [Test]
    public void OnlyPlatformRejectionsMeanUnavailable() =>
        Gen.String.Sample(static message => CmsEcCurves.IsUnavailable(new CryptographicException(message))
            && CmsEcCurves.IsUnavailable(new NotSupportedException(message)) && !CmsEcCurves.IsUnavailable(new InvalidOperationException(message)));

    /// <summary>Encodes a named-curve parameter.</summary>
    /// <param name="oid">The curve OID.</param>
    /// <returns>The complete DER OID.</returns>
    private static byte[] EncodeOid(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        return writer.Encode();
    }

    /// <summary>The identity and permitted digest widths of a curve.</summary>
    /// <param name="Oid">The dotted identifier.</param>
    /// <param name="Id">The curve kind.</param>
    /// <param name="Bits">The size of its field.</param>
    /// <param name="Allowed">Its permitted SHA-2 and SHA-3 digest widths.</param>
    private sealed record Curve(string Oid, CmsEcCurve Id, int Bits, int[] Allowed);
}
