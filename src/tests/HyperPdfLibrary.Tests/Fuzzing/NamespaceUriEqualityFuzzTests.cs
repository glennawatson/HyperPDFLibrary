// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares namespace identity with ordinary PDF string decoding, including damaged Unicode.</summary>
public sealed class NamespaceUriEqualityFuzzTests
{
    /// <summary>A size large enough to require the pooled Unicode buffers.</summary>
    private const int LongLength = 512;

    /// <summary>A string compares equal to its decoded text in UTF-8 and both UTF-16 byte orders.</summary>
    [Test]
    public void EncodingDoesNotChangeNamespaceIdentity() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf("utf-8", "utf-16", "utf-16BE", "latin1"), Gen.Bool).Sample(static (data, name, longInput) =>
        {
            var encoding = Encoding.GetEncoding(name);
            var body = longInput ? data.Concat(Enumerable.Repeat((byte)'z', LongLength)).ToArray() : data;
            byte[] raw = [.. encoding.Preamble, .. body];
            var decoded = PdfText.Decode(raw);
            using var budget = FuzzInputs.Budget();
            foreach (var alternate in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode })
            {
                byte[] equivalent = [.. alternate.Preamble, .. alternate.GetBytes(decoded)];
                if (!NamespaceUriEquality.Equal(raw, equivalent, budget.Token) || !NamespaceUriEquality.Equal(equivalent, raw, budget.Token))
                {
                    return false;
                }
            }

            byte[] distinct = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes($"{decoded}Z")];
            return !NamespaceUriEquality.Equal(raw, distinct, budget.Token) && NamespaceUriEquality.Equal(raw, raw, budget.Token);
        });

    /// <summary>Unicode lengths count characters, and special PDFDocEncoding bytes retain their decoded identities.</summary>
    [Test]
    public void UnmarkedNamesCompareByDecodedCharacters() =>
        Gen.Byte.Sample(static value =>
        {
            byte[] unmarked = [value];
            byte[] marked = [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(PdfText.Decode(unmarked))];
            using var budget = FuzzInputs.Budget();
            return NamespaceUriEquality.Equal(unmarked, marked, budget.Token)
                && !NamespaceUriEquality.Equal(unmarked, [value, value], budget.Token)
                && !NamespaceUriEquality.Equal(marked, [0xFE, 0xFF], budget.Token);
        });

    /// <summary>Truncating the output buffer is an error, not a shorter but apparently equal namespace.</summary>
    [Test]
    public void InsufficientUtf8StorageIsRejected() =>
        Gen.Byte.Sample(static value =>
        {
            byte[] bytes = [(byte)'A', value];
            try
            {
                _ = NamespaceUriEquality.DecodeUtf8(bytes, []);
                return false;
            }
            catch (PdfException)
            {
                return true;
            }
        });
}
