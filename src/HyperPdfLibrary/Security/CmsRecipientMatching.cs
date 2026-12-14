// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Security.Cryptography.X509Certificates;

namespace HyperPdfLibrary.Security;

/// <summary>Matches CMS recipient identifiers against a certificate.</summary>
internal static class CmsRecipientMatching
{
    /// <summary>Reads the issuer and serial number a recipient can name a certificate by.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The identity.</returns>
    internal static CmsRecipientIdentity Identify(X509Certificate2 certificate) =>
        new(certificate, certificate.IssuerName.RawData, certificate.SerialNumberBytes);

    /// <summary>
    /// Determines whether an IssuerAndSerialNumber names the certificate: the issuer's DER and the serial number's bytes
    /// are the same.
    /// </summary>
    /// <param name="contents">The IssuerAndSerialNumber's contents.</param>
    /// <param name="identity">The certificate.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    /// <exception cref="AsnContentException">The value is damaged.</exception>
    internal static bool IssuerAndSerialMatches(ReadOnlySpan<byte> contents, CmsRecipientIdentity identity)
    {
        var issuer = CmsDer.ReadEncoded(ref contents);
        var serial = CmsDer.ReadContents(ref contents, Asn1Tag.Integer);
        return issuer.SequenceEqual(identity.Issuer.Span) && serial.SequenceEqual(identity.SerialNumber.Span);
    }

    /// <summary>
    /// Determines whether a subject key identifier names the certificate. The certificate's identifier is read only here,
    /// because most recipients name the issuer and serial number instead.
    /// </summary>
    /// <param name="identifier">The identifier's bytes.</param>
    /// <param name="identity">The certificate.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    internal static bool SubjectKeyMatches(ReadOnlySpan<byte> identifier, CmsRecipientIdentity identity)
    {
        foreach (var extension in identity.Certificate.Extensions)
        {
            if (extension is X509SubjectKeyIdentifierExtension subjectKey)
            {
                return identifier.SequenceEqual(subjectKey.SubjectKeyIdentifierBytes.Span);
            }
        }

        // Without the extension, writers hash either the public key bits (RFC 5280 4.2.1.2) or, as Windows and .NET do, the
        // whole SubjectPublicKeyInfo.
        return identifier.SequenceEqual(HashedKey(identity.Certificate, X509SubjectKeyIdentifierHashAlgorithm.Sha1).Span)
            || identifier.SequenceEqual(HashedKey(identity.Certificate, X509SubjectKeyIdentifierHashAlgorithm.CapiSha1).Span);
    }

    /// <summary>Gets an identifier hashed from a certificate's public key.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="algorithm">What to hash.</param>
    /// <returns>The identifier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlyMemory<byte> HashedKey(X509Certificate2 certificate, X509SubjectKeyIdentifierHashAlgorithm algorithm) =>
        new X509SubjectKeyIdentifierExtension(certificate.PublicKey, algorithm, false).SubjectKeyIdentifierBytes;
}
