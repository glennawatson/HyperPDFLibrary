// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a PDF MAC is attached to, and found in, signature containers of any permitted shape.</summary>
public sealed class PdfMacSignatureFuzzTests
{
    /// <summary>The longest signature value and token sampled.</summary>
    private const int Longest = 64;

    /// <summary>The context tag number of a signer's unsigned attributes.</summary>
    private const int Unsigned = 1;

    /// <summary>The object identifier of an attribute that is not the PDF MAC.</summary>
    private const string OtherOid = "1.2.3";

    /// <summary>A token attached to any container is found, with the signature value and everything else kept.</summary>
    [Test]
    public void AttachedTokensAreFound() =>
        Gen.Select(Gen.Byte.Array[1, Longest], Gen.Byte.Array[0, Longest], Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (value, payload, certificates, existing, more) =>
            {
                var other = Attribute(OtherOid, MacDer.Null());
                var signer = Signer(value, certificates, existing ? MacDer.Context(Unsigned, true, other) : []);
                var container = Container(certificates, more ? [signer, Signer(value, false, [])] : [signer], []);
                var token = MacDer.Octets(payload);
                var attached = PdfMacSignatureAttachment.Attach(container, token);
                var lookup = PdfMacSignature.Find(attached, out var tokenRange, out var signatureRange);
                return lookup == PdfMacSignatureLookup.Found
                    && CryptographicOperations.FixedTimeEquals(attached.AsSpan(tokenRange), token)
                    && attached.AsSpan(signatureRange).SequenceEqual(value)
                    && (!existing || attached.AsSpan().IndexOf(other) >= 0)
                    && PdfMacSignature.Find(container, out _, out _) == PdfMacSignatureLookup.NotFound;
            });

    /// <summary>Data after the signers is kept by attaching.</summary>
    [Test]
    public void AttachingKeepsTrailingData() =>
        Gen.Byte.Array[1, Longest].Sample(static value =>
        {
            var trailing = MacDer.Octets(value);
            var container = Container(false, [Signer(value, false, [])], trailing);
            var attached = PdfMacSignatureAttachment.Attach(container, MacDer.Null());
            return attached.AsSpan().IndexOf(trailing) >= 0;
        });

    /// <summary>A token that is absent, doubled or damaged is reported as such.</summary>
    [Test]
    public void ReportsContainersWithoutOneToken() =>
        Gen.Select(Gen.Byte.Array[1, Longest], Gen.Byte.Array[0, Longest]).Sample(static (value, junk) =>
        {
            const string mac = PdfMacOids.MacDataText;
            var other = Container(false, [Signer(value, false, MacDer.Context(Unsigned, true, Attribute(OtherOid, MacDer.Null())))], []);
            var doubled = Container(false, [Signer(value, false, MacDer.Context(Unsigned, true, Attribute(mac, MacDer.Null(), MacDer.Null())))], []);
            var broken = Container(false, [Signer(value, false, MacDer.Context(Unsigned, true, MacDer.Null()))], []);
            var empty = Container(false, [Signer([], false, [])], []);
            return PdfMacSignature.Find(other, out _, out _) == PdfMacSignatureLookup.NotFound
                && PdfMacSignature.Find(doubled, out _, out _) == PdfMacSignatureLookup.Malformed
                && PdfMacSignature.Find(broken, out _, out _) == PdfMacSignatureLookup.Malformed
                && PdfMacSignature.Find(empty, out _, out var nothing) == PdfMacSignatureLookup.NotFound && nothing.Equals(0..0)
                && PdfMacSignature.Find(junk, out _, out _) == PdfMacSignatureLookup.Malformed;
        });

    /// <summary>Builds a SignerInfo.</summary>
    /// <param name="value">The signature value.</param>
    /// <param name="signedAttributes">Whether it has signed attributes.</param>
    /// <param name="unsigned">The encoded unsigned attributes, or nothing.</param>
    /// <returns>The DER.</returns>
    private static byte[] Signer(byte[] value, bool signedAttributes, byte[] unsigned) =>
        MacDer.Sequence(
            MacDer.Integer(1),
            MacDer.Sequence(),
            MacDer.Sequence(),
            signedAttributes ? MacDer.Context(0, true, Attribute(OtherOid, MacDer.Null())) : [],
            MacDer.Sequence(),
            MacDer.Octets(value),
            unsigned);

    /// <summary>Builds a ContentInfo around SignedData.</summary>
    /// <param name="certificates">Whether it has certificates.</param>
    /// <param name="signers">The signers.</param>
    /// <param name="trailing">What follows the signers.</param>
    /// <returns>The DER.</returns>
    private static byte[] Container(bool certificates, byte[][] signers, byte[] trailing) =>
        MacDer.Sequence(
            MacDer.Oid("1.2.840.113549.1.7.2"),
            MacDer.Context(
                0,
                true,
                MacDer.Sequence(
                    MacDer.Integer(1),
                    MacDer.SetOf(),
                    MacDer.Sequence(),
                    certificates ? MacDer.Context(0, true, MacDer.Sequence()) : [],
                    MacDer.SetOf(signers),
                    trailing)));

    /// <summary>Builds an attribute.</summary>
    /// <param name="oid">The type.</param>
    /// <param name="values">The values.</param>
    /// <returns>The DER.</returns>
    private static byte[] Attribute(string oid, params byte[][] values) => MacDer.Sequence(MacDer.Oid(oid), MacDer.SetOf(values));
}
