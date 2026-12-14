// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography.X509Certificates;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>Writes the recipient identifiers of a CMS envelope.</summary>
internal static class CmsRecipientNames
{
    /// <summary>Writes an identifier for a certificate.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="name">How to name it.</param>
    internal static void Write(AsnWriter writer, X509Certificate2 certificate, CmsRecipientName name)
    {
        if (name is CmsRecipientName.KeyIdentifier or CmsRecipientName.OtherKeyIdentifier)
        {
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)))
            {
                var identifier = KeyIdentifier(certificate);
                identifier[0] ^= (byte)(name == CmsRecipientName.OtherKeyIdentifier ? 1 : 0);
                writer.WriteOctetString(identifier);
            }

            return;
        }

        using (writer.PushSequence())
        {
            writer.WriteEncodedValue(certificate.IssuerName.RawData);
            var serial = certificate.SerialNumberBytes.ToArray();
            serial[^1] ^= (byte)(name == CmsRecipientName.OtherSerial ? 1 : 0);
            writer.WriteInteger(serial);
        }
    }

    /// <summary>Gets a certificate's subject key identifier, or the SHA-1 of its public key when it has none.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The identifier.</returns>
    internal static byte[] KeyIdentifier(X509Certificate2 certificate)
    {
        var extension = certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().FirstOrDefault()
            ?? new X509SubjectKeyIdentifierExtension(certificate.PublicKey, X509SubjectKeyIdentifierHashAlgorithm.Sha1, false);
        return extension.SubjectKeyIdentifierBytes.ToArray();
    }
}
