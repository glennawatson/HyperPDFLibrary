// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how CMS fields are located in enclosing DER values, including absent and incomplete fields.</summary>
public sealed class CmsSignerReaderFuzzTests
{
    /// <summary>The CMS data OID.</summary>
    private const string DataOid = "1.2.840.113549.1.7.1";

    /// <summary>The CMS signed data OID.</summary>
    private const string SignedOid = "1.2.840.113549.1.7.2";

    /// <summary>The explicit content wrapper and signed-attributes tag.</summary>
    private static readonly Asn1Tag Explicit = new(TagClass.ContextSpecific, 0, true);

    /// <summary>Gets an encoded NULL for deliberately absent or differently typed values.</summary>
    private static byte[] NullValue { get; } = [0x05, 0x00];

    /// <summary>Optional content, attributes and certificates do not change the reported signature bytes.</summary>
    [Test]
    public void SlicesReferToOriginalBytes() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (payload, attributes, detached) =>
        {
            var octets = Pack(w => w.WriteOctetString(payload));
            var content = detached ? Sequence(Oid(DataOid)) : Sequence(Oid(DataOid), Wrap(octets));
            var algorithm = Sequence(Oid(DataOid));
            var attr = attributes ? Wrap(NullValue) : [];
            var signer = Sequence(NullValue, NullValue, algorithm, attr, algorithm, octets);
            var der = Container(content, Set(signer));
            return CmsSignerReader.TryRead(der, out var layout) && der.AsSpan(layout.Signature).SequenceEqual(payload)
                && der.AsSpan(layout.SignedAttributes).SequenceEqual(attr) && der.AsSpan(layout.SignatureAlgorithm).SequenceEqual(algorithm)
                && der.AsSpan(layout.DigestAlgorithm).SequenceEqual(algorithm) && der.AsSpan(layout.Content).SequenceEqual(detached ? [] : payload);
        });

    /// <summary>Missing fields at every enclosing level reject the signer without returning partial ranges.</summary>
    [Test]
    public void IncompleteFieldsDoNotReturnSigner() =>
        FuzzInputs.Bytes.Sample(static payload =>
        {
            var octets = Pack(w => w.WriteOctetString(payload));
            var content = Sequence(Oid(DataOid));
            var valid = Sequence(NullValue, NullValue, NullValue, NullValue, octets);
            byte[][] invalid =
            [
                [], Sequence(), Sequence(Oid(SignedOid)), Sequence(Oid(SignedOid), NullValue), Sequence(Oid(SignedOid), Wrap(NullValue)),
                Envelope(Sequence()), Envelope(Sequence(NullValue)), Envelope(Sequence(NullValue, NullValue)), Envelope(Sequence(NullValue, NullValue, NullValue)),
                Container(content, []), Container(content, Set(NullValue)), Container(content, Set(Sequence())), Container(content, Set(Sequence(NullValue))),
                Container(content, Set(Sequence(NullValue, NullValue))), Container(content, Set(Sequence(NullValue, NullValue, NullValue))),
                Container(content, Set(Sequence(NullValue, NullValue, NullValue, Wrap()))), Container(content, Set(Sequence(NullValue, NullValue, NullValue, NullValue))),
                Container(content, Set(Sequence(NullValue, NullValue, NullValue, NullValue, NullValue))),
            ];
            var emptySignature = Container(content, Set(Sequence(NullValue, NullValue, NullValue, NullValue, Pack(static w => w.WriteOctetString([])))));
            return Array.TrueForAll(invalid, static der => !CmsSignerReader.TryRead(der, out var layout) && layout == default)
                && CmsSignerReader.TryRead(emptySignature, out var empty) && empty.Signature.Equals(default(Range))
                && Array.TrueForAll(new[] { Sequence(), Sequence(Oid(DataOid), NullValue), Sequence(Oid(DataOid), Wrap(NullValue)) }, broken =>
                {
                    var der = Container(broken, Set(valid));
                    return CmsSignerReader.TryRead(der, out var layout) && der.AsSpan(layout.Content).IsEmpty;
                });
        });

    /// <summary>Encodes a SignedData structure with the supplied content and signer set.</summary>
    /// <param name="content">The encapsulated content info.</param>
    /// <param name="signers">The encoded signer set.</param>
    /// <returns>The enclosing CMS value.</returns>
    private static byte[] Container(byte[] content, byte[] signers) =>
        Envelope(Sequence(NullValue, Set(), content, Wrap(), signers));

    /// <summary>Wraps signed data in a ContentInfo.</summary>
    /// <param name="signed">The signed data sequence.</param>
    /// <returns>The ContentInfo.</returns>
    private static byte[] Envelope(byte[] signed) => Sequence(Oid(SignedOid), Wrap(signed));

    /// <summary>Encodes an object identifier.</summary>
    /// <param name="oid">The dotted identifier.</param>
    /// <returns>The encoded identifier.</returns>
    private static byte[] Oid(string oid) => Pack(w => w.WriteObjectIdentifier(oid));

    /// <summary>Encodes a sequence of already encoded values.</summary>
    /// <param name="fields">The child values.</param>
    /// <returns>The complete sequence.</returns>
    private static byte[] Sequence(params byte[][] fields) => Construct(Asn1Tag.Sequence, fields);

    /// <summary>Encodes a set of at most one child value.</summary>
    /// <param name="fields">The child values.</param>
    /// <returns>The complete set.</returns>
    private static byte[] Set(params byte[][] fields) => Construct(Asn1Tag.SetOf, fields);

    /// <summary>Encodes an explicit context-specific wrapper.</summary>
    /// <param name="fields">The child values.</param>
    /// <returns>The wrapper.</returns>
    private static byte[] Wrap(params byte[][] fields) => Construct(Explicit, fields);

    /// <summary>Stores encoded children under the given constructed tag.</summary>
    /// <param name="tag">The outer tag.</param>
    /// <param name="fields">The child values. Empty entries stand for absent fields.</param>
    /// <returns>The composite value.</returns>
    private static byte[] Construct(Asn1Tag tag, byte[][] fields) =>
        Pack(writer =>
        {
            using var scope = tag == Asn1Tag.SetOf ? writer.PushSetOf() : writer.PushSequence(tag);
            foreach (var field in fields)
            {
                if (field.Length > 0)
                {
                    writer.WriteEncodedValue(field);
                }
            }
        });

    /// <summary>Writes one DER value.</summary>
    /// <param name="write">The writing operation.</param>
    /// <returns>The encoded value.</returns>
    private static byte[] Pack(Action<AsnWriter> write)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        write(writer);
        return writer.Encode();
    }
}
