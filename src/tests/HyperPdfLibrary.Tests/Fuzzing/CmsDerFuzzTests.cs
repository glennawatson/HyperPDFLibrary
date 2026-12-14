// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the span-based CMS reader against lengths and tags written by the ASN.1 library.</summary>
public sealed class CmsDerFuzzTests
{
    /// <summary>The reader returns the octets of each field and advances by its encoded size.</summary>
    [Test]
    public void ConsecutiveFieldsKeepTheirBoundaries() =>
        Gen.Select(FuzzInputs.Bytes, FuzzInputs.Bytes).Sample(static (first, second) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteOctetString(first);
            var boundary = writer.GetEncodedLength();
            writer.WriteOctetString(second);
            var fields = writer.Encode();
            var offset = 0;
            return !CmsDer.TryReadChild(fields, Asn1Tag.Integer, out _)
                && CmsDer.TryReadChild(fields, Asn1Tag.PrimitiveOctetString, out var child) && child.SequenceEqual(first)
                && CmsDer.TryNext(fields, ref offset, out var tag, out var start, out var content)
                && tag == Asn1Tag.PrimitiveOctetString && start == 0 && offset == boundary && content.SequenceEqual(first)
                && CmsDer.TryNext(fields, ref offset, out tag, out start, out content)
                && tag == Asn1Tag.PrimitiveOctetString && start == boundary && offset == fields.Length && content.SequenceEqual(second)
                && !CmsDer.TryNext(fields, ref offset, out _, out start, out content) && start == fields.Length && content.IsEmpty;
        });

    /// <summary>A truncated octet string reports no field and leaves the starting offset alone.</summary>
    [Test]
    public void IncompleteFieldDoesNotAdvance() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Int[0, int.MaxValue]).Sample(static (value, position) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteOctetString(value);
            var encoding = writer.Encode();
            var truncated = encoding.AsSpan(0, position % encoding.Length);
            var offset = 0;
            return !CmsDer.TryNext(truncated, ref offset, out _, out var start, out var content) && offset == 0 && start == 0 && content.IsEmpty
                && !CmsDer.TryReadChild(truncated, Asn1Tag.PrimitiveOctetString, out _);
        });
}
