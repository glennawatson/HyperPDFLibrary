// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks decryption of primitive and segmented CMS content against the original plaintext.</summary>
public sealed class CmsContentDecryptionFuzzTests
{
    /// <summary>The NIST AES-128-CBC identifier.</summary>
    private const string Cbc = "2.16.840.1.101.3.4.1.2";

    /// <summary>Octet-string segment boundaries need not coincide with cipher blocks.</summary>
    [Test]
    public void BothContentFormsRecoverThePlaintext() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte.Array[CmsAlgorithms.Aes128KeyLength], Gen.Byte.Array[PdfSecurityHandler.AesBlock], Gen.Bool).Sample(static (plain, key, iv, split) =>
        {
            using var aes = Aes.Create();
            aes.SetKey(key);
            var info = Encode(Cbc, iv, aes.EncryptCbc(plain, iv), split);
            var result = CmsContentDecryption.Decrypt(info, key);
            return CmsContentDecryption.KeyLength(info) == key.Length && result.Outcome == CmsRecipientOutcome.Opened && plain.AsSpan().SequenceEqual(result.Content);
        });

    /// <summary>Reports unusable cipher parameters and invalid padding without exposing any plaintext.</summary>
    [Test]
    public void InvalidParametersReturnDamaged() =>
        Gen.Select(Gen.Byte.Array[CmsAlgorithms.Aes128KeyLength], Gen.Byte.Array[PdfSecurityHandler.AesBlock]).Sample(static (key, iv) =>
        {
            using var aes = Aes.Create();
            aes.SetKey(key);
            var badPadding = aes.EncryptCbc(new byte[PdfSecurityHandler.AesBlock], iv, PaddingMode.None);
            var info = Encode(Cbc, iv, badPadding, false);
            var unknown = Encode("1.2.3", iv, badPadding, false);
            return CmsContentDecryption.Decrypt(info, key) == CmsRecipientResult.Damaged
                && CmsContentDecryption.Decrypt(info, key.AsSpan(1)) == CmsRecipientResult.Damaged
                && CmsContentDecryption.Decrypt(unknown, []) == CmsRecipientResult.Damaged
                && CmsContentDecryption.KeyLength(unknown) == 0
                && CmsContentDecryption.Decrypt(Encode(Cbc, iv.AsSpan(1), badPadding, false), key) == CmsRecipientResult.Damaged
                && CmsContentDecryption.Decrypt(Encode(Cbc, iv, badPadding.AsSpan(1), false), key) == CmsRecipientResult.Damaged
                && CmsContentDecryption.Decrypt(Encode(Cbc, iv, [], false), key) == CmsRecipientResult.Damaged;
        });

    /// <summary>Writes the fields of an EncryptedContentInfo in BER order.</summary>
    /// <param name="oid">The content cipher identifier.</param>
    /// <param name="iv">The encoded IV.</param>
    /// <param name="ciphertext">The encrypted data, or empty to omit the optional field.</param>
    /// <param name="split">Whether to segment the data after the first byte.</param>
    /// <returns>The encoded fields.</returns>
    private static byte[] Encode(string oid, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext, bool split)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        writer.WriteObjectIdentifier("1.2.840.113549.1.7.1");
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            writer.WriteOctetString(iv);
        }

        if (split)
        {
            using var segments = writer.PushSequence(CmsDer.Constructed0);
            writer.WriteOctetString(ciphertext[..1]);
            writer.WriteOctetString(ciphertext[1..]);
        }
        else if (!ciphertext.IsEmpty)
        {
            writer.WriteOctetString(ciphertext, CmsDer.Primitive0);
        }

        return writer.Encode();
    }
}
