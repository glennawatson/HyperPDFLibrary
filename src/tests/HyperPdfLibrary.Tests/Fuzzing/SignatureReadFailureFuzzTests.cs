// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which failures the signature readers treat as damaged input, and the signed attributes PAdES requires.</summary>
public sealed class SignatureReadFailureFuzzTests
{
    /// <summary>The content type attribute.</summary>
    private const string ContentTypeOid = "1.2.840.113549.1.9.3";

    /// <summary>The message digest attribute.</summary>
    private const string MessageDigestOid = "1.2.840.113549.1.9.4";

    /// <summary>Damaged data is reported, and a programming error is left to propagate.</summary>
    [Test]
    public void OnlyInputFailuresAreTreatedAsDamage() =>
        Gen.OneOf(
                Gen.Const(new Failure(new CryptographicException(), true, true)),
                Gen.Const(new Failure(new AsnContentException(), true, true)),
                Gen.Const(new Failure(new InvalidOperationException(), true, false)),
                Gen.Const(new Failure(new ArgumentException("unrelated"), false, false)))
            .Sample(static sample => PdfCmsVerifier.IsMalformed(sample.Exception) == sample.Malformed && PdfRevocationChecker.IsDamaged(sample.Exception) == sample.Damaged);

    /// <summary>Both the content type and the message digest must be present.</summary>
    [Test]
    public void BothRequiredAttributesMustBePresent() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (contentType, digest) =>
        {
            var oids = new HashSet<string>(StringComparer.Ordinal);
            if (contentType)
            {
                _ = oids.Add(ContentTypeOid);
            }

            if (digest)
            {
                _ = oids.Add(MessageDigestOid);
            }

            return PdfPadesReader.HasContentTypeAndDigest(oids) == (contentType && digest);
        });

    /// <summary>An exception a reader can meet, and how each classifier should answer.</summary>
    /// <param name="Exception">The failure.</param>
    /// <param name="Malformed">Whether the CMS reader treats it as a damaged container.</param>
    /// <param name="Damaged">Whether the revocation reader treats it as damaged data.</param>
    private sealed record Failure(Exception Exception, bool Malformed, bool Damaged);
}
