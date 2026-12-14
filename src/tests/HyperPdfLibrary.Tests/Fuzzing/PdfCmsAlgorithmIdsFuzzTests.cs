// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the DER identifiers a PDF signature declares for its digest and signing key.</summary>
public sealed class PdfCmsAlgorithmIdsFuzzTests
{
    /// <summary>The deepest identifier includes explicitly tagged PSS parameters and a nested mask generator.</summary>
    private const int MaxDepth = 8;

    /// <summary>Each ECDSA digest has its own identifier with no parameters; the standalone digest is not that identifier.</summary>
    [Test]
    public void EllipticCurveIdentifiersDistinguishDigests() =>
        Gen.OneOf(
            new Identifier(CmsDigestAlgorithm.Sha256, "1.2.840.10045.4.3.2"),
            new Identifier(CmsDigestAlgorithm.Sha384, "1.2.840.10045.4.3.3"),
            new Identifier(CmsDigestAlgorithm.Sha512, "1.2.840.10045.4.3.4"),
            new Identifier(CmsDigestAlgorithm.Sha3_256, "2.16.840.1.101.3.4.3.10"),
            new Identifier(CmsDigestAlgorithm.Sha3_384, "2.16.840.1.101.3.4.3.11"),
            new Identifier(CmsDigestAlgorithm.Sha3_512, "2.16.840.1.101.3.4.3.12"),
            new Identifier(CmsDigestAlgorithm.Shake256, "1.3.6.1.5.5.7.6.33")).Sample(static item =>
        {
            var writer = new DerWriter(stackalloc int[MaxDepth], 1);
            try
            {
                PdfCmsAlgorithmIds.WriteSignature(ref writer, PdfSignatureAlgorithm.Ecdsa, item.Digest);
                PdfCmsAlgorithmIds.WriteDigest(ref writer, item.Digest);
                var reader = new AsnReader(writer.ToArray(), AsnEncodingRules.DER);
                var signature = reader.ReadSequence();
                var digest = reader.ReadSequence();
                return signature.ReadObjectIdentifier() == item.AlgorithmOid && digest.ReadObjectIdentifier() == CmsDigests.Oid(item.Digest)
                    && !signature.HasData && !digest.HasData && !reader.HasData;
            }
            finally
            {
                writer.Dispose();
            }
        });

    /// <summary>An unknown digest or missing key algorithm cannot be advertised as an ECDSA signature.</summary>
    [Test]
    public void UnknownIdentifiersAreNotWritten() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (digestOnly, knownKey) =>
        {
            var writer = new DerWriter(stackalloc int[MaxDepth], 1);
            try
            {
                if (digestOnly)
                {
                    PdfCmsAlgorithmIds.WriteDigest(ref writer, CmsDigestAlgorithm.Unknown);
                }
                else
                {
                    var algorithm = knownKey ? PdfSignatureAlgorithm.Ecdsa : PdfSignatureAlgorithm.None;
                    PdfCmsAlgorithmIds.WriteSignature(ref writer, algorithm, knownKey ? CmsDigestAlgorithm.Unknown : CmsDigestAlgorithm.Sha256);
                }

                return false;
            }
            catch (NotSupportedException)
            {
                return true;
            }
            finally
            {
                writer.Dispose();
            }
        });

    /// <summary>The signature identifier assigned to a digest.</summary>
    /// <param name="Digest">The digest.</param>
    /// <param name="AlgorithmOid">The ECDSA identifier.</param>
    private sealed record Identifier(CmsDigestAlgorithm Digest, string AlgorithmOid);
}
