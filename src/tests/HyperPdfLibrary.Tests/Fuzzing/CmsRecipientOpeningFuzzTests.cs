// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each CMS recipient opens, or is refused for the right reason, whichever part of it is changed.</summary>
public sealed class CmsRecipientOpeningFuzzTests
{
    /// <summary>The number of envelopes sampled.</summary>
    private const int Samples = 8;

    /// <summary>The shortest content: long enough for two cipher blocks.</summary>
    private const int MinimumContent = 16;

    /// <summary>The longest content.</summary>
    private const int MaximumContent = 64;

    /// <summary>The length of an AES-128 key.</summary>
    private const int Aes128 = 16;

    /// <summary>The length of an AES-192 key.</summary>
    private const int Aes192 = 24;

    /// <summary>The bytes of a P-256 uncompressed point's first coordinate and prefix.</summary>
    private const int CompressedPoint = 33;

    /// <summary>The bytes cut from the end of an envelope to truncate it.</summary>
    private const int Cut = 5;

    /// <summary>The distance from the end of an envelope to the last byte of the block before last.</summary>
    private const int ChainByte = 17;

    /// <summary>The length of a content key.</summary>
    private const int KeyLength = 32;

    /// <summary>The cofactor Diffie-Hellman scheme with SHA-1.</summary>
    private const string CofactorScheme = "1.3.133.16.840.63.0.3";

    /// <summary>The brainpoolP320r1 curve, which the library does not list as a curve with a cofactor of one.</summary>
    private const string Brainpool320 = "1.3.36.3.3.2.8.1.1.9";

    /// <summary>A DER INTEGER, standing in for DSA parameters and a public key.</summary>
    private static readonly byte[] Integer = [2, 1, 1];

    /// <summary>The key of a recipient.</summary>
    private static readonly X509Certificate2 Elliptic = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP256);

    /// <summary>An RSA recipient.</summary>
    private static readonly X509Certificate2 Rsa = RecipientCertificates.Rsa();

    /// <summary>A second RSA recipient.</summary>
    private static readonly X509Certificate2 OtherRsa = RecipientCertificates.Rsa();

    /// <summary>Gets random content.</summary>
    private static Gen<byte[]> Content { get; } = Gen.Byte.Array[MinimumContent, MaximumContent];

    /// <summary>Every key agreement shape gives the content or the documented failure.</summary>
    [Test]
    public void KeyAgreementRecipientsReportEveryOutcome() =>
        Content.Sample(
            static plain =>
            {
                foreach (var (shape, expected) in Shapes())
                {
                    var result = CmsRecipientOpening.Open([shape.Build(Elliptic, plain)], Elliptic);
                    if (result.Outcome != expected || (expected == CmsRecipientOutcome.Opened && !result.Content.AsSpan().SequenceEqual(plain)))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A recipient for a certificate without its private key, or of another key type, says so.</summary>
    [Test]
    public void KeyAgreementRecipientsNeedTheRightPrivateKey() =>
        Content.Sample(
            static plain =>
            {
                using var publicOnly = RecipientCertificates.PublicOnly(Elliptic);
                var envelope = new CmsEnvelopeShape().Build(Elliptic, plain);
                var named = new CmsEnvelopeShape().Build(Rsa, Elliptic, plain);
                return CmsRecipientOpening.Open([envelope], publicOnly).Outcome == CmsRecipientOutcome.PrivateKeyMissing
                    && CmsRecipientOpening.Open([named], Rsa).Outcome == CmsRecipientOutcome.Unsupported
                    && CmsRecipientOpening.Open([envelope], Rsa).Outcome == CmsRecipientOutcome.NotForCertificate;
            },
            iter: Samples);

    /// <summary>The first list that opens wins, and otherwise the most telling failure is kept.</summary>
    [Test]
    public void ListsKeepTheMostTellingOutcome() =>
        Content.Sample(
            static plain =>
            {
                var good = new CmsEnvelopeShape().Build(Elliptic, plain);
                var other = new CmsEnvelopeShape { Name = CmsRecipientName.OtherSerial }.Build(Elliptic, plain);
                var damaged = new CmsEnvelopeShape { Content = CmsContentShape.Absent }.Build(Elliptic, plain);
                byte[] broken = [.. good.AsSpan(0, good.Length - Cut)];
                return Open(other, good) == CmsRecipientOutcome.Opened
                    && Open(broken, other) == CmsRecipientOutcome.Malformed
                    && Open(damaged, broken) == CmsRecipientOutcome.Damaged
                    && Open(other, other) == CmsRecipientOutcome.NotForCertificate;
            },
            iter: Samples);

    /// <summary>RSA key transport recipients, named either way, open with their key and report what is missing without it.</summary>
    [Test]
    public void KeyTransportRecipientsReportEveryOutcome() =>
        Gen.Select(Content, Gen.Bool).Sample(
            static (plain, byIdentifier) =>
            {
                var envelope = Transport(plain, byIdentifier, Rsa);
                var both = Transport(plain, byIdentifier, Rsa, OtherRsa);
                var damaged = envelope.ToArray();
                damaged[^ChainByte] ^= byte.MaxValue;
                using var publicOnly = RecipientCertificates.PublicOnly(Rsa);
                var opened = CmsRecipientOpening.Open([envelope], Rsa);
                return opened.Content.AsSpan().SequenceEqual(plain)
                    && CmsRecipientOpening.Open([both], Rsa).Content.AsSpan().SequenceEqual(plain)
                    && CmsRecipientOpening.Open([both], OtherRsa).Content.AsSpan().SequenceEqual(plain)
                    && CmsRecipientOpening.Open([envelope], publicOnly).Outcome == CmsRecipientOutcome.PrivateKeyMissing
                    && CmsRecipientOpening.Open([envelope], OtherRsa).Outcome == CmsRecipientOutcome.NotForCertificate
                    && CmsRecipientOpening.Open([damaged], Rsa).Outcome == CmsRecipientOutcome.Damaged;
            },
            iter: Samples);

    /// <summary>A key transport recipient naming an elliptic curve key, or one the envelope does not list, is refused.</summary>
    [Test]
    public void KeyTransportNeedsAnRsaKey() =>
        Content.Sample(
            static plain =>
            {
                var writer = new AsnWriter(AsnEncodingRules.DER);
                using (writer.PushSequence())
                {
                    writer.WriteInteger(0);
                    CmsRecipientNames.Write(writer, Elliptic, CmsRecipientName.IssuerAndSerial);
                }

                var encoded = writer.Encode();
                var info = new AsnReader(encoded, AsnEncodingRules.DER).PeekContentBytes();
                using var rsa = Rsa.GetRSAPrivateKey()!;
                return CmsKeyTransport.Open([], info.Span, CmsRecipientMatching.Identify(Elliptic)).Outcome == CmsRecipientOutcome.Unsupported
                    && CmsKeyTransport.Decrypt(Transport(plain, false, OtherRsa), Rsa, rsa).Outcome == CmsRecipientOutcome.Damaged;
            },
            iter: Samples);

    /// <summary>A cofactor scheme is refused on a curve not known to have a cofactor of one; the standard scheme opens.</summary>
    [Test]
    public void RefusesCofactorSchemesOnUnlistedCurves()
    {
        using var certificate = UnlistedCurveCertificate();
        Content.Sample(
            plain =>
            {
                var standard = new CmsEnvelopeShape().Build(certificate, plain);
                var cofactor = new CmsEnvelopeShape { Scheme = CofactorScheme }.Build(certificate, plain);
                return CmsRecipientOpening.Open([standard], certificate).Outcome == CmsRecipientOutcome.Opened
                    && CmsRecipientOpening.Open([cofactor], certificate).Outcome == CmsRecipientOutcome.Unsupported;
            },
            iter: Samples);
    }

    /// <summary>A certificate whose key may not receive content is refused by the envelope writer.</summary>
    [Test]
    public void EnvelopeWriterRefusesUnusableKeyUsage() =>
        Content.Sample(
            static plain =>
            {
                using var signingRsa = RecipientCertificates.Rsa(X509KeyUsageFlags.DigitalSignature);
                using var signingCurve = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP256, X509KeyUsageFlags.DigitalSignature);
                using var dsa = DsaCertificate();
                return Array.TrueForAll(
                    [signingRsa, signingCurve, dsa],
                    certificate => Refused(() => _ = CmsEnvelopedDataWriter.Write(plain, [certificate], RandomNumberGenerator.Fill), PdfError.Certificate));
            },
            iter: 2);

    /// <summary>A key the provider cannot use counts as no key.</summary>
    [Test]
    public void UnusableProviderKeysCountAsMissing() =>
        Gen.Bool.Sample(static fails =>
        {
            var key = CmsPrivateKeys.Usable<object>(Rsa, fails ? static _ => throw new CryptographicException() : static certificate => certificate.Subject);
            return (key is null) == fails;
        });

    /// <summary>A cofactor scheme needs a curve with cofactor one, and only a point of the right size on a known curve makes a key.</summary>
    [Test]
    public void RefusesUnusableCurves() =>
        Gen.Select(Gen.Byte.Array[0, MaximumContent], Gen.Bool).Sample(static (point, cofactor) =>
        {
            using var key = Elliptic.GetECDiffieHellmanPublicKey()!;
            var named = key.ExportParameters(false);

            // sect163k1 is a binary curve with cofactor 2.
            var binary = ECCurve.CreateFromValue("1.3.132.0.1");
            return CmsKeyAgreement.IsRefusedCofactor(cofactor, default) == cofactor
                && CmsKeyAgreement.IsRefusedCofactor(cofactor, binary) == cofactor
                && !CmsKeyAgreement.IsRefusedCofactor(cofactor, named.Curve)
                && CmsKeyAgreement.CreatePeer(named, point.AsSpan(0, Math.Min(point.Length, MinimumContent))) is null;
        });

    /// <summary>Only the providers' ways of refusing a point are taken as a bad point.</summary>
    [Test]
    public void TellsRejectedPointsFromOtherFailures() =>
        Gen.Bool.Sample(static windows =>
            CmsKeyAgreement.IsRejectedPoint(new CryptographicException(), windows)
            && CmsKeyAgreement.IsRejectedPoint(new PlatformNotSupportedException(), windows) == windows
            && !CmsKeyAgreement.IsRejectedPoint(new ArgumentException("x"), windows)
            && CmsKeyAgreement.IsDamage(new AsnContentException()) && CmsKeyAgreement.IsDamage(new CryptographicException())
            && CmsKeyAgreement.IsDamage(new ArgumentException("x")) && !CmsKeyAgreement.IsDamage(new PlatformNotSupportedException()));

    /// <summary>Envelopes the library writes for every kind of recipient open for each of them.</summary>
    [Test]
    public void WrittenEnvelopesOpenForEveryRecipient() =>
        Content.Sample(
            static plain =>
            {
                using var p384 = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP384);
                using var p521 = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP521);
                X509Certificate2[] recipients = [Elliptic, p384, p521, Rsa];
                var mixed = CmsEnvelopedDataWriter.Write(plain, recipients, RandomNumberGenerator.Fill);
                var rsaOnly = CmsEnvelopedDataWriter.Write(plain, [Rsa], RandomNumberGenerator.Fill);
                return Array.TrueForAll(recipients, certificate => CmsRecipientOpening.Open([mixed], certificate).Content.AsSpan().SequenceEqual(plain))
                    && CmsRecipientOpening.Open([rsaOnly], Rsa).Content.AsSpan().SequenceEqual(plain);
            },
            iter: Samples);

    /// <summary>A certificate that cannot take a recipient of a kind is refused with a plain reason.</summary>
    [Test]
    public void WritersRefuseUnusableCertificates() =>
        Gen.Byte.Array[KeyLength].Sample(
            static key =>
                Refused(() => CmsKeyAgreementWriter.Write(new(AsnEncodingRules.DER), Rsa, key), PdfError.Certificate)
                && Refused(() => CmsKeyTransportWriter.Write(new(AsnEncodingRules.DER), Elliptic, key), PdfError.Certificate)
                && Refused(() => CmsKeyAgreementWriter.Write(new(AsnEncodingRules.DER), Elliptic, key.AsSpan(1)), PdfError.Security)
                && Refused(static () => _ = CmsKeyAgreementWriter.RequireNamedCurve(default, Elliptic), PdfError.Certificate),
            iter: Samples);

    /// <summary>Gets the outcome of two recipient lists for the elliptic curve recipient.</summary>
    /// <param name="first">The first list.</param>
    /// <param name="second">The second list.</param>
    /// <returns>The outcome.</returns>
    private static CmsRecipientOutcome Open(byte[] first, byte[] second) => CmsRecipientOpening.Open([first, second], Elliptic).Outcome;

    /// <summary>Gets whether a write is refused with an error.</summary>
    /// <param name="action">The write.</param>
    /// <param name="error">The expected error.</param>
    /// <returns>Whether it was.</returns>
    private static bool Refused(Action action, PdfError error)
    {
        try
        {
            action();
            return false;
        }
        catch (PdfException exception)
        {
            return exception.Error == error;
        }
    }

    /// <summary>Creates a certificate on a curve not listed as having a cofactor of one, or skips where there is none.</summary>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 UnlistedCurveCertificate()
    {
        try
        {
            return RecipientCertificates.EllipticCurve(ECCurve.CreateFromValue(Brainpool320));
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or CryptographicException)
        {
            Skip.Test($"brainpoolP320r1 is not available on this computer: {exception.Message}");
            throw;
        }
    }

    /// <summary>Creates a certificate with a DSA key, which cannot receive content.</summary>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 DsaCertificate()
    {
        using var signer = PdfTestKeys.CreateEcdsa();
        var request = new CertificateRequest(
            new("CN=DSA Recipient"),
            new PublicKey(new Oid("1.2.840.10040.4.1"), new(Integer), new(Integer)),
            HashAlgorithmName.SHA256);
        var now = TimeProvider.System.GetUtcNow();
        return request.Create(new("CN=DSA Issuer"), X509SignatureGenerator.CreateForECDsa(signer), now.AddDays(-1), now.AddDays(1), [1]);
    }

    /// <summary>Writes an RSA key transport envelope with the framework's writer.</summary>
    /// <param name="plain">The content.</param>
    /// <param name="byIdentifier">Whether to name recipients by subject key identifier.</param>
    /// <param name="recipients">The recipients.</param>
    /// <returns>The DER.</returns>
    private static byte[] Transport(byte[] plain, bool byIdentifier, params X509Certificate2[] recipients)
    {
        EnvelopedCms cms = new(new(plain), new(new(CmsEnvelopeShape.Cbc256)));
        var list = new CmsRecipientCollection();
        var type = byIdentifier ? SubjectIdentifierType.SubjectKeyIdentifier : SubjectIdentifierType.IssuerAndSerialNumber;
        foreach (var certificate in recipients)
        {
            _ = list.Add(new(type, certificate));
        }

        cms.Encrypt(list);
        return cms.Encode();
    }

    /// <summary>Lists the key agreement envelopes and what each gives.</summary>
    /// <returns>The shapes.</returns>
    private static IEnumerable<(CmsEnvelopeShape Shape, CmsRecipientOutcome Outcome)> Shapes()
    {
        var plain = new CmsEnvelopeShape();
        yield return (plain, CmsRecipientOutcome.Opened);
        yield return (plain with { Ukm = [1] }, CmsRecipientOutcome.Opened);
        yield return (plain with { Name = CmsRecipientName.KeyIdentifier }, CmsRecipientOutcome.Opened);
        yield return (plain with { OtherKeyFirst = true }, CmsRecipientOutcome.Opened);
        yield return (plain with { OtherKinds = true }, CmsRecipientOutcome.Opened);
        yield return (plain with { OtherKinds = true, Name = CmsRecipientName.OtherSerial }, CmsRecipientOutcome.NotForCertificate);
        yield return (plain with { OriginatorInfo = true }, CmsRecipientOutcome.Opened);
        yield return (plain with { Content = CmsContentShape.Constructed }, CmsRecipientOutcome.Opened);
        yield return (plain with { Scheme = "1.3.132.1.14.1", Hash = HashAlgorithmName.SHA256 }, CmsRecipientOutcome.Opened);
        yield return (plain with { Scheme = "1.3.132.1.11.2", Hash = HashAlgorithmName.SHA384 }, CmsRecipientOutcome.Opened);
        yield return (plain with { Scheme = "1.3.132.1.11.3", Hash = HashAlgorithmName.SHA512 }, CmsRecipientOutcome.Opened);
        yield return (plain with { Scheme = "1.3.133.16.840.63.0.3" }, CmsRecipientOutcome.Opened);
        yield return (plain with { Wrap = "2.16.840.1.101.3.4.1.5", WrapLength = Aes128, Cipher = "2.16.840.1.101.3.4.1.2", ContentKeyLength = Aes128 }, CmsRecipientOutcome.Opened);
        yield return (plain with { Wrap = "2.16.840.1.101.3.4.1.25", WrapLength = Aes192, Cipher = "2.16.840.1.101.3.4.1.22", ContentKeyLength = Aes192 }, CmsRecipientOutcome.Opened);
        yield return (plain with { Name = CmsRecipientName.OtherSerial }, CmsRecipientOutcome.NotForCertificate);
        yield return (plain with { Name = CmsRecipientName.OtherKeyIdentifier }, CmsRecipientOutcome.NotForCertificate);
        yield return (plain with { Originator = CmsOriginatorShape.KeyIdentifier }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Originator = CmsOriginatorShape.OtherAlgorithm }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Point = static point => [1, .. point.AsSpan(1, CompressedPoint - 1)] }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Scheme = "1.2.3" }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Wrap = null }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Wrap = "1.2.3" }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Cipher = "1.2.840.113549.3.7" }, CmsRecipientOutcome.Unsupported);
        yield return (plain with { Point = static point => [.. point.AsSpan(0, point.Length - 1), (byte)(point[^1] ^ 1)] }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Point = static point => point[..^1] }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Wrapped = static wrapped => wrapped[..^1] }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Wrapped = static wrapped => [.. wrapped.AsSpan(0, wrapped.Length - 1), (byte)(wrapped[^1] ^ 1)] }, CmsRecipientOutcome.Damaged);
        yield return (plain with { StrayAfterWrap = true }, CmsRecipientOutcome.Opened);
        yield return (plain with { Content = CmsContentShape.NullIv }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Content = CmsContentShape.Absent }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Content = CmsContentShape.Odd }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Content = CmsContentShape.BadPadding }, CmsRecipientOutcome.Damaged);
        yield return (plain with { Content = CmsContentShape.ShortIv }, CmsRecipientOutcome.Damaged);
        yield return (plain with { ContentType = "1.2.840.113549.1.7.1" }, CmsRecipientOutcome.Malformed);
    }
}
