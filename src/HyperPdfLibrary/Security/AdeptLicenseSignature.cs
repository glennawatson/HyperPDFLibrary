// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace HyperPdfLibrary.Security;

/// <summary>Hashes the ADEPT binary XML representation and verifies its RSA signature.</summary>
internal static class AdeptLicenseSignature
{
    /// <summary>The element marker.</summary>
    private const byte StartElement = 1;

    /// <summary>The end of attributes marker.</summary>
    private const byte EndAttributes = 2;

    /// <summary>The end of element marker.</summary>
    private const byte EndElement = 3;

    /// <summary>The text marker.</summary>
    private const byte Text = 4;

    /// <summary>The attribute marker.</summary>
    private const byte Attribute = 5;

    /// <summary>The leading byte in an unsigned RSA type-1 block.</summary>
    private const byte TypeOne = 1;

    /// <summary>The required padding byte in a type-1 block.</summary>
    private const byte PaddingByte = 0xff;

    /// <summary>The minimum number of padding bytes in a type-1 block.</summary>
    private const int MinimumPaddingBytes = 8;

    /// <summary>The greatest XML depth processed recursively.</summary>
    private const int MaxDepth = 32;

    /// <summary>Hashes the current element and leaves the reader after it.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="reader">The licence at an opening element.</param>
    /// <param name="cancellationToken">Cancels hashing.</param>
    /// <returns>Whether the element contains attributes, children or text.</returns>
    /// <exception cref="PdfException">The element is malformed or is too deeply nested.</exception>
    internal static bool ReadElement(IncrementalHash hash, XmlReader reader, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (reader.Depth > MaxDepth)
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence has too many levels of XML.");
        }

        var hasContent = reader.HasAttributes;
        AppendStart(hash, reader);
        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
        }
        else
        {
            reader.ReadStartElement();
            hasContent |= ReadBody(hash, reader, cancellationToken);
            reader.ReadEndElement();
        }

        AppendEnd(hash);
        return hasContent;
    }

    /// <summary>Hashes a start element and its ordered attributes without advancing the reader.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="reader">The licence at an opening element.</param>
    internal static void AppendStart(IncrementalHash hash, XmlReader reader)
    {
        hash.AppendData([StartElement]);
        AppendField(hash, reader.NamespaceURI);
        AppendField(hash, reader.LocalName);
        if (reader.HasAttributes)
        {
            AppendAttributes(hash, reader);
        }

        hash.AppendData([EndAttributes]);
    }

    /// <summary>Hashes the closing marker of a licence element.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AppendEnd(IncrementalHash hash) => hash.AppendData([EndElement]);

    /// <summary>Hashes text in the current licence element.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="value">The exact text value.</param>
    internal static void AppendText(IncrementalHash hash, string value)
    {
        hash.AppendData([Text]);
        AppendField(hash, value);
    }

    /// <summary>Verifies an ADEPT RSA type-1 block containing a bare SHA-1 digest.</summary>
    /// <param name="key">The trusted issuer's public key.</param>
    /// <param name="digest">The binary XML digest.</param>
    /// <param name="signature">The signature from the licence.</param>
    /// <returns>Whether the complete block matches the required padding and digest.</returns>
    internal static bool Verify(RSA key, ReadOnlySpan<byte> digest, ReadOnlySpan<byte> signature)
    {
        var publicKey = key.ExportParameters(false);
        var modulus = publicKey.Modulus!;
        if (signature.Length != modulus.Length || signature.SequenceCompareTo(modulus) >= 0)
        {
            return false;
        }

        // ADEPT uses PKCS #1 type-1 padding with the bare digest in place of an ASN.1 DigestInfo.
        var value = BigInteger.ModPow(new(signature, true, true), new(publicKey.Exponent!, true, true), new(modulus, true, true));
        var block = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var separator = block.Length - digest.Length - 1;
        return block.Length == modulus.Length - 1
            && separator > MinimumPaddingBytes
            && block[0] == TypeOne
            && block[separator] == 0
            && !block.AsSpan(1, separator - 1).ContainsAnyExcept(PaddingByte)
            && CryptographicOperations.FixedTimeEquals(block.AsSpan(separator + 1), digest);
    }

    /// <summary>Hashes the contents until the end of the current element.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="reader">The licence inside an element.</param>
    /// <param name="cancellationToken">Cancels hashing.</param>
    /// <returns>Whether there is child content.</returns>
    /// <exception cref="PdfException">The XML body ended unexpectedly.</exception>
    private static bool ReadBody(IncrementalHash hash, XmlReader reader, CancellationToken cancellationToken)
    {
        var hasContent = false;
        while (reader.MoveToContent() is not XmlNodeType.EndElement)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasContent = true;
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    _ = ReadElement(hash, reader, cancellationToken);
                    break;
                }

                case XmlNodeType.Text or XmlNodeType.CDATA:
                {
                    AppendText(hash, reader.Value);
                    _ = reader.Read();
                    break;
                }

                default:
                {
                    throw new PdfException(PdfError.Security, "The signed ADEPT text is incomplete.");
                }
            }
        }

        return hasContent;
    }

    /// <summary>Hashes attributes ordered by namespace and local name.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="reader">The licence at an opening element with attributes.</param>
    private static void AppendAttributes(IncrementalHash hash, XmlReader reader)
    {
        var attributes = new List<SignedAttribute>(reader.AttributeCount);
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
            {
                attributes.Add(new(reader.NamespaceURI, reader.LocalName, reader.Value));
            }
        }

        _ = reader.MoveToElement();
        attributes.Sort(static (left, right) =>
        {
            var order = string.CompareOrdinal(left.Namespace, right.Namespace);
            return order != 0 ? order : string.CompareOrdinal(left.Name, right.Name);
        });
        foreach (var attribute in attributes)
        {
            hash.AppendData([Attribute]);
            AppendField(hash, attribute.Namespace);
            AppendField(hash, attribute.Name);
            AppendField(hash, attribute.Value);
        }
    }

    /// <summary>Hashes a length-prefixed UTF-8 field.</summary>
    /// <param name="hash">The ongoing licence digest.</param>
    /// <param name="text">The field to encode.</param>
    /// <exception cref="PdfException">The field exceeds the ADEPT length limit.</exception>
    private static void AppendField(IncrementalHash hash, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > ushort.MaxValue)
        {
            throw new PdfException(PdfError.Security, "An ADEPT licence field exceeds its length limit.");
        }

        Span<byte> length = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }

    /// <summary>An attribute included in the signed representation.</summary>
    /// <param name="Namespace">The XML namespace.</param>
    /// <param name="Name">The local name.</param>
    /// <param name="Value">The XML value.</param>
    private readonly record struct SignedAttribute(string Namespace, string Name, string Value);
}
