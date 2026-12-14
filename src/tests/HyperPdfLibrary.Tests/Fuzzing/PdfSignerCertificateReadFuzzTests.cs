// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads generated and damaged signing certificates.</summary>
public sealed class PdfSignerCertificateReadFuzzTests
{
    /// <summary>The number of generated certificates.</summary>
    private const int Samples = 3000;

    /// <summary>The most attribute sets in a subject, and attributes in a set.</summary>
    private const int MostAttributes = 3;

    /// <summary>The most bytes changed in a damaged certificate.</summary>
    private const int MostChanges = 4;

    /// <summary>The bits of a P-256 key.</summary>
    private const int P256Bits = 256;

    /// <summary>Every complete certificate is read, with the last readable common name, and every short one is refused.</summary>
    [Test]
    public void GeneratedCertificatesAreReadOrRefused()
    {
        var subject = Gen.Enum<CertificateNameAttribute>().Array[0, MostAttributes].Array[0, MostAttributes];
        var count = Gen.Frequency((1, Gen.Int[0, SyntheticCertificates.Fields - 1]), (MostAttributes, Gen.Const(SyntheticCertificates.Fields)));
        var parts = Gen.Frequency((1, Gen.Int[0, 1]), (MostAttributes, Gen.Const(CertificateShape.WholeKey)));
        Gen.Select(Gen.Bool, count, subject, parts, Gen.Enum<CertificateKeyAlgorithm>(), Gen.Enum<CertificateKeyContents>())
            .Select(static (version, fields, names, key, algorithm, bits) => new CertificateShape(version, fields, names, key, algorithm, bits))
            .Sample(Reads, iter: Samples);
    }

    /// <summary>A certificate with bytes changed or cut off is read or refused, never anything else.</summary>
    [Test]
    public void DamagedCertificatesAreReadOrRefused()
    {
        var der = SignatureFixtures.Signer.RawData;
        var change = Gen.Select(Gen.Int[0, der.Length - 1], Gen.Byte, static (at, value) => new Change(at, value));
        Gen.Select(change.Array[0, MostChanges], Gen.Int[0, der.Length]).Sample(
            (changes, length) =>
            {
                var damaged = der.ToArray();
                foreach (var (at, value) in changes)
                {
                    damaged[at] = value;
                }

                try
                {
                    var certificate = PdfSignerCertificate.Read(damaged[..length]);
                    _ = certificate.CommonName();
                    return certificate.KeyBits >= 0;
                }
                catch (CryptographicException)
                {
                    return true;
                }
            },
            iter: Samples);
    }

    /// <summary>A length too large to hold, inside a value of indefinite length, is refused as a bad certificate.</summary>
    [Test]
    public void ImpossibleLengthsAreRefused() =>
        Gen.Byte.Array[1 + 1 + 1].Sample(static low =>
        {
            byte[] damaged = [0x30, 0x80, 0x02, 0x84, 0xFF, .. low];
            try
            {
                _ = PdfSignerCertificate.Read(damaged);
                return false;
            }
            catch (CryptographicException)
            {
                return true;
            }
        });

    /// <summary>Reads one synthetic certificate and compares it with what it holds.</summary>
    /// <param name="shape">The certificate.</param>
    /// <returns><see langword="true"/> when the result matches.</returns>
    private static bool Reads(CertificateShape shape)
    {
        var whole = shape.Count == SyntheticCertificates.Fields && shape.KeyParts == CertificateShape.WholeKey && shape.Algorithm != CertificateKeyAlgorithm.None;
        try
        {
            var certificate = PdfSignerCertificate.Read(SyntheticCertificates.Encode(shape));
            return whole
                && certificate.CommonName() == ExpectedName(shape.Subject)
                && certificate.KeyBits == ExpectedBits(shape)
                && certificate.IsEllipticCurve == shape.Algorithm is CertificateKeyAlgorithm.P256
                    or CertificateKeyAlgorithm.UnknownCurve
                    or CertificateKeyAlgorithm.ExplicitCurve
                    or CertificateKeyAlgorithm.NoCurve;
        }
        catch (CryptographicException)
        {
            return !whole;
        }
    }

    /// <summary>Gets the common name a reader should report.</summary>
    /// <param name="sets">The subject.</param>
    /// <returns>The first readable common name of the last set that has one.</returns>
    private static string? ExpectedName(IReadOnlyList<CertificateNameAttribute[]> sets)
    {
        for (var s = sets.Count - 1; s >= 0; s--)
        {
            var found = Array.FindIndex(
                sets[s],
                static kind => kind is CertificateNameAttribute.Utf8 or CertificateNameAttribute.Printable or CertificateNameAttribute.Ia5 or CertificateNameAttribute.Bmp);
            if (found >= 0)
            {
                return SyntheticCertificates.Text(s, found);
            }
        }

        return null;
    }

    /// <summary>Gets the key size a reader should report.</summary>
    /// <param name="shape">The certificate.</param>
    /// <returns>The bits.</returns>
    private static int ExpectedBits(CertificateShape shape) => shape.Algorithm switch
    {
        CertificateKeyAlgorithm.Rsa => shape.Bits == CertificateKeyContents.Modulus ? SyntheticCertificates.ModulusBits : 0,
        CertificateKeyAlgorithm.P256 => P256Bits,
        _ => 0,
    };

    /// <summary>One byte to change.</summary>
    /// <param name="At">Its position.</param>
    /// <param name="Value">Its new value.</param>
    private sealed record Change(int At, byte Value);
}
