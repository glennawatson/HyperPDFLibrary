// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the refusals and less common paths of signing and signature reading.</summary>
public sealed class SigningRefusalFuzzTests
{
    /// <summary>The number of inputs sampled.</summary>
    private const int Samples = 8;

    /// <summary>The longest data signed or read.</summary>
    private const int MaximumLength = 64;

    /// <summary>The longest digest.</summary>
    private const int HashCapacity = 64;

    /// <summary>The number of signer choices.</summary>
    private const int Signers = 3;

    /// <summary>The object number of the catalog.</summary>
    private const int Catalog = 1;

    /// <summary>The object number of the page tree.</summary>
    private const int Tree = 2;

    /// <summary>The object number of the page.</summary>
    private const int Leaf = 3;

    /// <summary>The size of the cross-reference table.</summary>
    private const int Size = 4;

    /// <summary>A digest problem is named for each unusable digest, signer and provider.</summary>
    [Test]
    public void NamesEveryDigestProblem() =>
        Gen.Select(Gen.Enum<PdfDigestMethod>(), Gen.Enum<CmsDigestStatus>(), Gen.Int[0, Signers - 1]).Sample(
            static (digest, status, kind) =>
            {
                using var rsa = RecipientCertificates.Rsa(X509KeyUsageFlags.DigitalSignature);
                using var elliptic = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP256);
                PdfSignerCertificate?[] signers = [null, PdfSignerCertificate.Read(rsa.RawData), PdfSignerCertificate.Read(elliptic.RawData)];
                var problem = PdfSigningChoices.DigestProblem(digest, signers[kind], status);
                var unusable = PdfSigningDigests.ToCms(digest) == CmsDigestAlgorithm.Unknown || status != CmsDigestStatus.Available;
                return !unusable || problem is not null;
            });

    /// <summary>A plan with a problem is refused.</summary>
    [Test]
    public void RefusesAPlanWithProblems() =>
        Gen.Const(0).Sample(
            static zero =>
            {
                using var document = PdfDocumentReader.Open(PlainPage(), null);
                var identity = new PdfSignerIdentity([SigningFixtures.SecondSigner.RawData], PdfSignatureAlgorithm.RsaPkcs1);
                try
                {
                    _ = PdfSigningEngine.PlanOrThrow(document, new() { Digest = PdfDigestMethod.Sha1 }, identity);
                    return false;
                }
                catch (PdfSigningRefusedException exception)
                {
                    return exception.Reasons.Count > zero;
                }
            },
            iter: 1);

    /// <summary>A document timestamp needs a timestamp client.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task TimestampsNeedAClient() =>
        Gen.Select(Gen.Int[0, MaximumLength], Gen.Enum<PdfDigestMethod>()).SampleAsync(
            static async (headroom, digest) =>
            {
                using var document = PdfDocumentReader.Open(PlainPage(), null);
                var options = new PdfSigningOptions { Headroom = headroom, TimestampDigest = digest };
                await Assert.That(async () => await PdfDocumentTimestamps.AddAsync(document, options, CancellationToken.None)).Throws<ArgumentException>();
            },
            iter: Samples);

    /// <summary>An elliptic-curve key signs SHAKE256 over the hash, and the signature verifies.</summary>
    [Test]
    public void SignsShakeWithEllipticCurveKeys()
    {
        Sha3SignatureValidationTests.RequireDigest(PdfDigestMethod.Shake256);
        using var key = PdfTestKeys.CreateEcdsa();
        using var signing = SigningCertificate(key);
        Gen.Byte.Array[0, MaximumLength].Sample(
            data =>
            {
                var signature = new PdfCertificateSigner(signing).Sign(data, PdfDigestMethod.Shake256);
                Span<byte> hash = stackalloc byte[HashCapacity];
                var length = CmsDigests.Hash(CmsDigestAlgorithm.Shake256, data, hash);
                return key.VerifyHash(hash[..length], signature, DSASignatureFormat.Rfc3279DerSequence);
            },
            iter: Samples);
    }

    /// <summary>Damaged signature containers have no signed attributes.</summary>
    [Test]
    public void DamagedContainersHaveNoAttributes() =>
        Gen.Byte.Array[0, MaximumLength].Sample(static contents =>
        {
            byte[] broken = [byte.MaxValue, .. contents];
            return PdfPadesReader.ReadSignedAttributes(broken).Count == 0;
        });

    /// <summary>A signed page whose replacement is not a page is a change of pages.</summary>
    [Test]
    public void ReportsReplacedPagesAsPageChanges() =>
        Gen.Int[1, MaximumLength].Sample(static number =>
        {
            var names = new PdfNameTable();
            var page = Typed(KnownName.Page);
            var tree = Typed(KnownName.Pages);
            var state = default(PdfRevisionComparison);
            return PdfRevisionClassification.SignedPageKind(in state, null, page) == PdfModificationKinds.Pages
                && PdfRevisionClassification.SignedPageKind(in state, tree, page) == PdfModificationKinds.Pages
                && PdfRevisionClassification.SignedPageKind(in state, page, tree) == PdfModificationKinds.Pages
                && PdfRevisionClassification.ClassifyDictionary(in state, number, page, names, null, page) is { Kind: PdfModificationKinds.Pages }
                && PdfRevisionClassification.ClassifyDictionary(in state, number, page, names, page, null) is { Kind: PdfModificationKinds.Pages };
        });

    /// <summary>A signed page that only gained nothing else is an annotation change.</summary>
    [Test]
    public void ReportsUnchangedPagesAsAnnotationChanges() =>
        Gen.Int[1, MaximumLength].Sample(static number =>
        {
            using var current = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            using var signed = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var state = new PdfRevisionComparison(current, signed, new(current.Names, signed.Names), -1, -1, -1, null, CancellationToken.None);
            var page = Typed(KnownName.Page);
            return PdfRevisionClassification.ClassifyDictionary(in state, number, page, current.Names, page, page) is { Kind: PdfModificationKinds.Annotation };
        });

    /// <summary>Builds a dictionary of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Typed(KnownName type)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Type, PdfValue.FromName(type));
        return dictionary;
    }

    /// <summary>Builds a one-page file.</summary>
    /// <returns>The file.</returns>
    private static byte[] PlainPage() =>
        new RawPdf()
            .Object(Catalog, "<< /Type /Catalog /Pages 2 0 R >>")
            .Object(Tree, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .Object(Leaf, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>")
            .Table(Size, "/Root 1 0 R")
            .ToArray();

    /// <summary>Creates a certificate that signs with an elliptic curve key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 SigningCertificate(ECDsa key)
    {
        var request = new CertificateRequest("CN=EC Signer", key, HashAlgorithmName.SHA256);
        var now = TimeProvider.System.GetUtcNow();
        return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
    }
}
