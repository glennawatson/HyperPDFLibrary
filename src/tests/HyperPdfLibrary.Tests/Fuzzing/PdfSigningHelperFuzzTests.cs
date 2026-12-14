// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Drives the signing helpers with the inputs a real signature never gives them.</summary>
public sealed class PdfSigningHelperFuzzTests
{
    /// <summary>The number of generated inputs.</summary>
    private const int Samples = 200;

    /// <summary>The longest generated signed attributes.</summary>
    private const int Longest = 16;

    /// <summary>The DER tag of a SET.</summary>
    private const byte SetTag = 0x31;

    /// <summary>The bytes of an object nothing reads while the document opens.</summary>
    private const int UnreadBytes = 4 << 20;

    /// <summary>The highest permission a lock grants.</summary>
    private const int HighestPermission = 3;

    /// <summary>The message of a missing key.</summary>
    private const string Missing = "missing";

    /// <summary>The certificates of a two-certificate chain.</summary>
    private const int ChainLength = 2;

    /// <summary>The samples of a property that makes certificates or signs.</summary>
    private const int CertificateSamples = 4;

    /// <summary>What is wrong with the signed file.</summary>
    private enum Damage
    {
        /// <summary>The file is as signed.</summary>
        None = 0,

        /// <summary>A signed byte changed.</summary>
        Content = 1,

        /// <summary>The byte range is wrong.</summary>
        ByteRange = 2,

        /// <summary>The signature value changed.</summary>
        Signature = 3,

        /// <summary>The plan names a field the file does not sign.</summary>
        OtherField = 4,
    }

    /// <summary>A key is handed back, and a missing one is refused.</summary>
    [Test]
    public void MissingKeysAreRefused() =>
        Gen.String.Sample(static problem =>
        {
            var key = new object();
            var kept = ReferenceEquals(PdfCertificateSigner.RequireKey(key, problem), key);
            try
            {
                _ = PdfCertificateSigner.RequireKey<object>(null, problem);
                return false;
            }
            catch (NotSupportedException exception)
            {
                return kept && exception.Message == new NotSupportedException(problem).Message;
            }
        });

    /// <summary>The signing certificate is embedded once, followed by the rest of its chain.</summary>
    [Test]
    public void TheChainFollowsTheSigner() =>
        Gen.Select(Gen.Char.AlphaNumeric.Array[1, Longest], Gen.Bool.Array[0, Longest]).Sample(
            static (letters, more) =>
            {
                var name = new string(letters);
                using var authority = PdfSigning.CreateCertificate($"Root {name}", null, true, TimeProvider.System);
                using var leaf = PdfSigning.CreateCertificate($"Leaf {name}", authority, false, TimeProvider.System);
                X509Certificate2[] chain = [leaf, authority, .. more.Select(isLeaf => isLeaf ? leaf : authority)];
                var embedded = PdfCertificateSigner.Embedded(leaf, chain);
                return embedded.Length == 1 + chain.Count(element => !ReferenceEquals(element, leaf))
                    && embedded[0].AsSpan().SequenceEqual(leaf.RawData)
                    && embedded.Skip(1).All(element => element.AsSpan().SequenceEqual(authority.RawData));
            },
            iter: CertificateSamples);

    /// <summary>A certificate with no private key, or one whose key may not sign, cannot sign.</summary>
    [Test]
    public void CertificatesThatCannotSignAreRefused() =>
        Gen.Select(Gen.Byte.Array[1, Longest], Gen.Byte.Array[1, Longest], Gen.Bool).Sample(
            static (data, serial, larger) =>
            {
                using var publicOnly = X509CertificateLoader.LoadCertificate(SignatureFixtures.Signer.RawData);
                using var key = ECDiffieHellman.Create(larger ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
                using var authority = PdfSigning.CreateCertificate("Agreement Root", null, true, TimeProvider.System);
                var request = new CertificateRequest(new X500DistinguishedName("CN=Agreement only"), new PublicKey(key), HashAlgorithmName.SHA256);
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyAgreement, true));
                using var issuerKey = authority.GetRSAPrivateKey()!;
                var generator = X509SignatureGenerator.CreateForRSA(issuerKey, RSASignaturePadding.Pkcs1);
                using var issued = request.Create(authority.SubjectName, generator, authority.NotBefore, authority.NotAfter, [1, .. serial]);
                using var agreement = issued.CopyWithPrivateKey(key);
                return Throws<ArgumentException>(() => _ = new PdfCertificateSigner(publicOnly))
                    && Throws<NotSupportedException>(() => _ = new PdfCertificateSigner(agreement).Sign(data, PdfDigestMethod.Sha256));
            },
            iter: CertificateSamples);

    /// <summary>A container is built only around attributes that are a DER SET.</summary>
    [Test]
    public void OnlyASetOfSignedAttributesIsStored()
    {
        var spec = new PdfCmsSpec(CmsDigestAlgorithm.Sha256, PdfSignatureAlgorithm.RsaPkcs1, PdfSignatureFormat.Pkcs7Detached, [SignatureFixtures.Signer.RawData], SigningFixtures.Time);
        Gen.Byte.Array[0, Longest].Sample(
            attributes =>
            {
                try
                {
                    _ = PdfCmsBuilder.Assemble(spec, attributes, [], []);
                    return attributes[0] == SetTag;
                }
                catch (ArgumentException)
                {
                    return attributes.Length == 0 || attributes[0] != SetTag;
                }
            },
            iter: Samples);
    }

    /// <summary>A digest that wrote nothing is not available.</summary>
    [Test]
    public void AnEmptyHashIsRefused() =>
        Gen.Select(Gen.Byte.Array[1, Longest], Gen.Enum<PdfDigestMethod>()).Sample(static (hash, digest) =>
        {
            var length = Math.Max(1, hash.Length - 1);
            return Throws<NotSupportedException>(() => _ = PdfSigningEngine.Taken(hash, 0, digest))
                && PdfSigningEngine.Taken(hash, length, digest).AsSpan().SequenceEqual(hash.AsSpan(0, length));
        });

    /// <summary>Certificates given in a list are embedded like those given in an array.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task ListedCertificatesAreEmbedded(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Char.AlphaNumeric.Array[0, Longest], Gen.Int[1, ChainLength]).SampleAsync(
            async (reason, count) =>
            {
                using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var options = PdfSigningOptions.Default with { Reason = new(reason) };
                var certificates = Enumerable.Repeat(SignatureFixtures.Signer.RawData, count).ToArray();
                IReadOnlyList<byte[]>[] shapes = [certificates, new List<byte[]>(certificates)];
                foreach (var listed in shapes)
                {
                    var identity = new PdfSignerIdentity(listed, PdfSignatureAlgorithm.RsaPkcs1);
                    var pending = await PdfDocumentSigning.PrepareAsync(document, options, identity, cancellationToken);
                    await Assert.That(pending.SignedAttributes.Length).IsGreaterThan(0);
                }
            },
            iter: CertificateSamples);

    /// <summary>A plan whose field is not in the copy of the document is refused.</summary>
    [Test]
    public void AFieldMissingFromTheCopyIsRefused() =>
        Gen.Int.Sample(
            static seen =>
            {
                using var withField = PdfDocumentReader.Open(SigningFixtures.WithEmptyField($"/Seen {seen}"), null);
                using var without = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var plan = PdfSigningPlanner.Plan(withField, new() { FieldName = "Approval" }, null).Plan;
                return PdfSigningEngine.OnCopy(withField, plan).Field is not null
                    && Throws<PdfSigningRefusedException>(() => _ = PdfSigningEngine.OnCopy(without, plan));
            },
            iter: CertificateSamples);

    /// <summary>A document read from a stream is loaded before it is timestamped, with or without a PDF MAC.</summary>
    /// <param name="cancellationToken">Cancels the timestamp.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task StreamedAndProtectedDocumentsTakeATimestamp(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[UnreadBytes, UnreadBytes + Longest], Gen.Int[0, Longest]).SampleAsync(
            async (size, headroom) =>
            {
                using var authority = new TestTimestampAuthority(SigningFixtures.Time);
                var options = new PdfSigningOptions { Timestamp = new TimestamperClient(authority), Headroom = headroom };

                // Larger than the open reads, so the rest is still to be loaded.
                await using var stream = new MemoryStream(MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] >>",
                    MiniPdf.Stream(string.Empty, new(' ', size))));
                using var streamed = await PdfDocumentReader.OpenAsync(stream, null, cancellationToken);
                var stamped = await PdfDocumentSigning.AddDocumentTimestampAsync(streamed, options, cancellationToken);
                await Assert.That(stamped.Bytes.Length).IsGreaterThan((int)stream.Length);

                var protection = MacProtection.Standard(false, MacProtection.MacRequired);
                using var document = PdfDocumentReader.Open(MacPdf.Create(protection, MacToken.Sha256, true), AesGcmPdf.OwnerPassword);
                var protectedResult = await PdfDocumentSigning.AddDocumentTimestampAsync(document, options, cancellationToken);
                using var reopened = PdfDocumentReader.Open(protectedResult.Bytes, AesGcmPdf.OwnerPassword);
                var integrity = await PdfDocumentMac.GetIntegrityAsync(reopened, cancellationToken);
                await Assert.That(integrity.Status).IsEqualTo(PdfMacStatus.Valid);
            },
            iter: 1 + 1);

    /// <summary>Every lock a field asks for is written into the signature, and it still checks out.</summary>
    [Test]
    public void EveryFieldLockSigns() =>
        Gen.Select(Gen.OneOf(Gen.Const("All"), Gen.Const("Include"), Gen.Const("Exclude")), Gen.Int[0, HighestPermission]).Sample(
            static (action, permission) =>
            {
                var granted = permission == 0 ? string.Empty : $"/P {permission}";
                var file = SigningFixtures.WithEmptyField("/Lock 5 0 R", $"<< /Type /SigFieldLock /Action /{action} /Fields [(a)] {granted} >>");
                var signed = SigningFixtures.Sign(file, SignatureFixtures.Signer, new() { FieldName = "Approval" });
                return SigningFixtures.Validate(signed, SignatureFixtures.Signer)[0].SignatureValid;
            },
            iter: Samples / HighestPermission);

    /// <summary>A container that signs something else fails the read back, and leaves the pending signature finished.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task AContainerForOtherBytesFailsTheReadBack(CancellationToken cancellationToken) =>
        Gen.Char.AlphaNumeric.Array[1, Longest].SampleAsync(
            async reason =>
            {
                using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var first = await PdfDocumentSigning.PrepareAsync(document, PdfSigningOptions.Default, signer.Identity, cancellationToken);
                var options = PdfSigningOptions.Default with { Reason = new(reason) };
                var second = await PdfDocumentSigning.PrepareAsync(document, options, signer.Identity, cancellationToken);
                var other = PdfCmsBuilder.Assemble(second.Spec, second.SignedAttributes, signer.Sign(second.SignedAttributes, second.Digest), []);

                await Assert.That(async () => await PdfDocumentSigning.CompleteWithContainerAsync(first, other, cancellationToken)).Throws<PdfException>();
            },
            iter: CertificateSamples);

    /// <summary>Cancelling while the container is written leaves the signature ready to complete.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task ACancelledWriteCanBeRetried(CancellationToken cancellationToken) =>
        Gen.Char.AlphaNumeric.Array[0, Longest].SampleAsync(
            async reason =>
            {
                using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var options = PdfSigningOptions.Default with { Reason = new(reason) };
                var pending = await PdfDocumentSigning.PrepareAsync(document, options, signer.Identity, cancellationToken);
                var container = PdfCmsBuilder.Assemble(pending.Spec, pending.SignedAttributes, signer.Sign(pending.SignedAttributes, pending.Digest), []);

                await Assert.That(() => PdfDocumentSigning.FinishPending(pending, container, new(true))).Throws<OperationCanceledException>();
                await Assert.That(PdfDocumentSigning.FinishPending(pending, container, cancellationToken).Bytes.Length).IsGreaterThan(0);
            },
            iter: CertificateSamples);

    /// <summary>Only the signature that was written, unchanged, passes the read back.</summary>
    [Test]
    public void DamagedSignaturesFailTheReadBack()
    {
        var signed = SigningFixtures.Sign(SignatureFixtures.Blank(), SignatureFixtures.Signer, new());
        using var blank = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
        var plan = PdfSigningPlanner.Plan(blank, PdfSigningOptions.Default, null).Plan;
        Gen.Enum<Damage>().Sample(
            damage =>
            {
                using var written = PdfDocumentReader.Open(Apply(signed, damage), null);
                var expected = damage == Damage.OtherField ? plan with { FieldName = Missing } : plan;
                try
                {
                    PdfSigningVerification.CheckSignature(written, expected);
                    return damage == Damage.None;
                }
                catch (PdfException)
                {
                    return damage != Damage.None;
                }
            },
            iter: Samples);
    }

    /// <summary>Determines whether an action throws an exception of a type.</summary>
    /// <typeparam name="TException">The exception type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>Whether it throws.</returns>
    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }

    /// <summary>Damages a signed file in one way.</summary>
    /// <param name="signed">The signed file.</param>
    /// <param name="damage">The damage.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Apply(byte[] signed, Damage damage)
    {
        byte[] copy = [.. signed];
        var bytes = copy.AsSpan();
        switch (damage)
        {
            case Damage.Content:
            {
                // The header's version digit is signed, and the file reads the same with another one.
                bytes[bytes.IndexOf("%PDF-1."u8) + "%PDF-1."u8.Length] ^= 1;
                break;
            }

            case Damage.ByteRange:
            {
                var at = bytes.IndexOf("/ByteRange"u8);
                var open = at + bytes[at..].IndexOf((byte)'[');
                bytes[open + 1] = (byte)'9';
                break;
            }

            case Damage.Signature:
            {
                // The last byte of the container is the end of the signature value.
                var hex = bytes.IndexOf("/Contents <"u8) + "/Contents <"u8.Length;
                var end = hex + bytes[hex..].IndexOf((byte)'>');
                var last = hex + bytes[hex..end].LastIndexOfAnyExcept((byte)'0');
                bytes[last - 1] = bytes[last - 1] == (byte)'A' ? (byte)'B' : (byte)'A';
                break;
            }

            default:
            {
                break;
            }
        }

        return copy;
    }
}
