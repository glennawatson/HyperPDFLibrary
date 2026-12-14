// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the ECDSA and Edwards signature identifiers independently of their parameters.</summary>
public sealed class CmsSignatureAlgorithmsFuzzTests
{
    /// <summary>Identifiers and their expected signature algorithms, including unassigned neighbouring arcs.</summary>
    private static readonly SignatureOid[] Identifiers =
    [
        new("1.3.101.112", CmsSignatureKind.Ed25519), new("1.3.101.113", CmsSignatureKind.Ed448),
        new("1.2.840.10045.2.1", CmsSignatureKind.Ecdsa), new("1.3.6.1.5.5.7.6.33", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Shake256),
        new("1.2.840.10045.4.1", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha1),
        new("1.2.840.10045.4.3.2", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha256),
        new("1.2.840.10045.4.3.3", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha384),
        new("1.2.840.10045.4.3.4", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha512),
        new("2.16.840.1.101.3.4.3.10", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha3_256),
        new("2.16.840.1.101.3.4.3.11", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha3_384),
        new("2.16.840.1.101.3.4.3.12", CmsSignatureKind.Ecdsa, CmsDigestAlgorithm.Sha3_512),
        new("1.2.840.10045.4.2"), new("1.2.840.10045.4"), new("1.2.840.10045.4.2.2"), new("1.2.840.10045.4.3.0"),
        new("2.16.840.1.101.3.4.3.9"), new("2.16.840.1.101.3.4.2.10"), new("1.2.3"),
    ];

    /// <summary>An algorithm identifier is classified by its OID, not by its optional parameters.</summary>
    [Test]
    public void IdentifierNamesSignature() =>
        Gen.Select(Gen.OneOf(Identifiers), FuzzInputs.Bytes, Gen.Bool).Sample(static (sample, parameters, present) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(sample.Oid);
                if (present)
                {
                    writer.WriteOctetString(parameters);
                }
            }

            return CmsSignatureAlgorithms.Read(writer.Encode()) == new CmsSignatureAlgorithm(sample.Kind, sample.Digest);
        });

    /// <summary>A missing sequence, missing identifier or non-OID identifier names no signature.</summary>
    [Test]
    public void OtherValueShapesHaveNoAlgorithm() =>
        Gen.Select(Gen.Bool, Gen.Bool, FuzzInputs.Bytes).Sample(static (outer, inner, content) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            if (outer)
            {
                using (writer.PushSequence())
                {
                    if (inner)
                    {
                        writer.WriteOctetString(content);
                    }
                }
            }
            else
            {
                writer.WriteOctetString(content);
            }

            return CmsSignatureAlgorithms.Read(writer.Encode()) == default;
        });

    /// <summary>A signature OID and its expected interpretation.</summary>
    /// <param name="Oid">The dotted identifier.</param>
    /// <param name="Kind">The signature kind.</param>
    /// <param name="Digest">The specified digest, if any.</param>
    private sealed record SignatureOid(string Oid, CmsSignatureKind Kind = default, CmsDigestAlgorithm Digest = default);
}
