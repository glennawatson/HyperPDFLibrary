// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between an Ed25519 signature over attributes and a signature over plain content.</summary>
public sealed class CmsEdDsaSignaturesFuzzTests
{
    /// <summary>The number of byte positions to sample in the independently signed fixture.</summary>
    private const int Samples = 12;

    /// <summary>Original content alone is not enough when the attributes are absent, truncated or the signature has changed.</summary>
    [Test]
    public void AttributeSignatureRequiresItsAttributes() =>
        Gen.Select(Gen.UInt, Gen.Byte[1, byte.MaxValue]).Sample(
            static (index, difference) =>
            {
                using var certificate = EcSignatures.Certificate("ed25519.crt");
                var original = EcSignatures.Signature("ed25519.p7s");
                var content = Sha3Signatures.Prepare().SignedBytes;
                if (!CmsSignerReader.TryRead(original, out var layout))
                {
                    return false;
                }

                var changed = original.ToArray();
                var signature = changed.AsSpan(layout.Signature);
                signature[(int)(index % (uint)signature.Length)] ^= difference;
                var noAttributes = layout with { SignedAttributes = default };
                var firstAttributeByte = layout.SignedAttributes.Start.GetOffset(original.Length);
                var truncated = layout with { SignedAttributes = firstAttributeByte..(firstAttributeByte + 1) };
                return CmsEdDsaSignatures.Verify(original, layout, content, certificate) == CmsSignatureStatus.Valid
                    && !CmsEdDsaSignatures.MessageDigestMatches(CmsDigestAlgorithm.Unknown, original.AsSpan(layout.SignedAttributes), content)
                    && CmsEdDsaSignatures.Verify(changed, layout, content, certificate) == CmsSignatureStatus.Invalid
                    && CmsEdDsaSignatures.Verify(original, noAttributes, content, certificate) == CmsSignatureStatus.Invalid
                    && CmsEdDsaSignatures.Verify(original, truncated, content, certificate) == CmsSignatureStatus.Invalid;
            },
            iter: Samples);
}
