// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ICC identity and four-character signatures directly from profile bytes.</summary>
public sealed class PdfAIccProfilesFuzzTests
{
    /// <summary>The ICC header locates the identity after the rendering intent.</summary>
    private const int IdOffset = 84;

    /// <summary>An ICC identity occupies sixteen bytes.</summary>
    private const int IdLength = 16;

    /// <summary>A nonzero stored ID takes precedence. Otherwise changing the flags and intent does not change the calculated ID.</summary>
    [Test]
    public void StoredAndCalculatedProfileIdsAgreeWithHeaderRules() =>
        Gen.Select(Gen.Byte[1, byte.MaxValue], Gen.Bool, Gen.Bool).Sample(static (value, stored, truncated) =>
        {
            const int flags = 44;
            const int intent = 64;
            var bytes = new byte[IdOffset + IdLength];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)(bytes.Length + (truncated ? 1 : 0)));
            var initial = PdfAIccProfiles.Identity(bytes);
            bytes[flags] = value;
            bytes[intent] = value;
            bytes[IdOffset] = stored ? value : (byte)0;
            var result = PdfAIccProfiles.Identity(bytes);
            return stored ? result.AsSpan().SequenceEqual(bytes.AsSpan(IdOffset)) : (result is null) == truncated && result.AsSpan().SequenceEqual(initial);
        });

    /// <summary>ICC signatures are read in network byte order, including colour spaces whose names are not special cases.</summary>
    [Test]
    public void SignatureSpellingIsBigEndian() =>
        Gen.OneOf(0U, 1U, PdfAIccProfiles.Rgb, PdfAIccProfiles.Cmyk, PdfAIccProfiles.Gray, PdfAIccProfiles.Lab, uint.MaxValue).Sample(static code =>
        {
            Span<byte> expected = stackalloc byte[sizeof(uint)];
            BinaryPrimitives.WriteUInt32BigEndian(expected, code);
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            return PdfAIccProfiles.SpaceText(code) == (code == 0 ? null : Encoding.Latin1.GetString(expected))
                && PdfAIccProfiles.Identity(new(new(doc, PdfALevel.PdfA4, budget.Token)), PdfAFontStreamsFuzzTests.ClosedStream(1)) is null;
        });
}
