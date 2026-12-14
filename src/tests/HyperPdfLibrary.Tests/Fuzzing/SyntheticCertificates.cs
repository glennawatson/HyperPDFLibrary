// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Encodes the parts of a certificate a signer reads, including shapes no certificate authority issues.</summary>
internal static class SyntheticCertificates
{
    /// <summary>The number of fields after the version.</summary>
    internal const int Fields = 6;

    /// <summary>The version number of a v3 certificate.</summary>
    private const int VersionThree = 2;

    /// <summary>The bits in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The OID of the common name attribute.</summary>
    private const string CommonName = "2.5.4.3";

    /// <summary>The OID of the organization attribute.</summary>
    private const string Organization = "2.5.4.10";

    /// <summary>The OID of an RSA key.</summary>
    private const string Rsa = "1.2.840.113549.1.1.1";

    /// <summary>The OID of an elliptic-curve key.</summary>
    private const string EllipticCurve = "1.2.840.10045.2.1";

    /// <summary>The OID of the P-256 curve.</summary>
    private const string P256 = "1.2.840.10045.3.1.7";

    /// <summary>The OID of an Ed25519 key, which is neither RSA nor elliptic-curve.</summary>
    private const string Ed25519 = "1.3.101.112";

    /// <summary>An OID that names no curve.</summary>
    private const string UnknownCurve = "1.2.3.4";

    /// <summary>A modulus whose top byte has its high bit set, so it is written with a leading zero.</summary>
    private static readonly byte[] Modulus = [0x80, 0x01, 0x02, 0x03];

    /// <summary>Gets the number of bits in the written modulus.</summary>
    internal static int ModulusBits => Modulus.Length * BitsPerByte;

    /// <summary>Encodes a certificate that holds the first <see cref="CertificateShape.Count"/> fields.</summary>
    /// <param name="shape">Which parts the certificate has.</param>
    /// <returns>The encoded certificate.</returns>
    internal static byte[] Encode(CertificateShape shape)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        using (writer.PushSequence())
        {
            if (shape.Version)
            {
                using var version = writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));
                writer.WriteInteger(VersionThree);
            }

            for (var field = 0; field < shape.Count; field++)
            {
                WriteField(writer, (CertificateField)field, shape);
            }
        }

        return writer.Encode();
    }

    /// <summary>Gets the text of the common name at a position.</summary>
    /// <param name="set">The set.</param>
    /// <param name="attribute">The attribute within the set.</param>
    /// <returns>The text.</returns>
    internal static string Text(int set, int attribute) => $"Signer {set}.{attribute}";

    /// <summary>Writes one field of the certificate body.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The field.</param>
    /// <param name="shape">Which parts the certificate has.</param>
    private static void WriteField(AsnWriter writer, CertificateField field, CertificateShape shape)
    {
        switch (field)
        {
            case CertificateField.Serial:
            {
                writer.WriteInteger(1);
                break;
            }

            case CertificateField.Subject:
            {
                WriteName(writer, shape.Subject);
                break;
            }

            case CertificateField.Key:
            {
                WriteKey(writer, shape);
                break;
            }

            default:
            {
                writer.PushSequence().Dispose();
                break;
            }
        }
    }

    /// <summary>Writes a name as a sequence of attribute sets.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sets">The attribute kinds of each set.</param>
    private static void WriteName(AsnWriter writer, IReadOnlyList<CertificateNameAttribute[]> sets)
    {
        using var name = writer.PushSequence();
        for (var s = 0; s < sets.Count; s++)
        {
            using var set = writer.PushSetOf();
            for (var a = 0; a < sets[s].Length; a++)
            {
                WriteAttribute(writer, sets[s][a], Text(s, a));
            }
        }
    }

    /// <summary>Writes one attribute.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="kind">The shape of the attribute.</param>
    /// <param name="text">The text of a common name.</param>
    private static void WriteAttribute(AsnWriter writer, CertificateNameAttribute kind, string text)
    {
        using var attribute = writer.PushSequence();
        if (kind == CertificateNameAttribute.NotAnIdentifier)
        {
            writer.WriteInteger(1);
            return;
        }

        writer.WriteObjectIdentifier(kind == CertificateNameAttribute.Organization ? Organization : CommonName);
        if (kind == CertificateNameAttribute.NoValue)
        {
            return;
        }

        writer.WriteCharacterString(StringType(kind), kind == CertificateNameAttribute.Empty ? string.Empty : text);
    }

    /// <summary>Gets the string type an attribute is written with.</summary>
    /// <param name="kind">The shape of the attribute.</param>
    /// <returns>The string type.</returns>
    private static UniversalTagNumber StringType(CertificateNameAttribute kind) => kind switch
    {
        CertificateNameAttribute.Printable => UniversalTagNumber.PrintableString,
        CertificateNameAttribute.Ia5 => UniversalTagNumber.IA5String,
        CertificateNameAttribute.Bmp => UniversalTagNumber.BMPString,
        CertificateNameAttribute.Visible => UniversalTagNumber.VisibleString,
        _ => UniversalTagNumber.UTF8String,
    };

    /// <summary>Writes the public key.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="shape">Which parts the certificate has.</param>
    private static void WriteKey(AsnWriter writer, CertificateShape shape)
    {
        using var info = writer.PushSequence();
        if (shape.KeyParts == 0)
        {
            return;
        }

        using (writer.PushSequence())
        {
            WriteAlgorithm(writer, shape.Algorithm);
        }

        if (shape.KeyParts == CertificateShape.WholeKey)
        {
            WriteKeyBits(writer, shape.Bits);
        }
    }

    /// <summary>Writes the key's algorithm identifier and parameters.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="algorithm">The algorithm.</param>
    private static void WriteAlgorithm(AsnWriter writer, CertificateKeyAlgorithm algorithm)
    {
        if (algorithm == CertificateKeyAlgorithm.None)
        {
            return;
        }

        writer.WriteObjectIdentifier(algorithm switch
        {
            CertificateKeyAlgorithm.Rsa => Rsa,
            CertificateKeyAlgorithm.Ed25519 => Ed25519,
            _ => EllipticCurve,
        });
        if (algorithm == CertificateKeyAlgorithm.ExplicitCurve)
        {
            writer.PushSequence().Dispose();
        }
        else if (algorithm is CertificateKeyAlgorithm.P256 or CertificateKeyAlgorithm.UnknownCurve)
        {
            writer.WriteObjectIdentifier(algorithm == CertificateKeyAlgorithm.P256 ? P256 : UnknownCurve);
        }
    }

    /// <summary>Writes the key itself.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bits">The shape of the key.</param>
    private static void WriteKeyBits(AsnWriter writer, CertificateKeyContents bits)
    {
        if (bits == CertificateKeyContents.Empty)
        {
            writer.WriteBitString([]);
            return;
        }

        var key = new AsnWriter(AsnEncodingRules.BER);
        using (key.PushSequence())
        {
            if (bits == CertificateKeyContents.Zero)
            {
                key.WriteInteger(0);
            }
            else if (bits == CertificateKeyContents.Modulus)
            {
                key.WriteIntegerUnsigned(Modulus);
            }
        }

        writer.WriteBitString(key.Encode());
    }
}
