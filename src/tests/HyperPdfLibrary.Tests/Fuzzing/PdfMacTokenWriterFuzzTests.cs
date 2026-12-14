// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the template length, authentication and content digests of generated MAC tokens.</summary>
public sealed class PdfMacTokenWriterFuzzTests
{
    /// <summary>Every permitted token authenticates its supplied digest bytes. Other CMS digests cannot be selected.</summary>
    /// <remarks>The SHA-3 availability error is reached on platforms without the corresponding native digest.</remarks>
    [Test]
    public void SizeAndContentFollowThePermittedDigest() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), Gen.Byte.Array[CmsDigests.MaxLength], Gen.Byte.Array[PdfMacKeys.SaltLength], Gen.Bool).Sample(static (algorithm, data, salt, attached) =>
        {
            var permitted = algorithm is not (CmsDigestAlgorithm.Sha1 or CmsDigestAlgorithm.Shake128 or CmsDigestAlgorithm.Shake256 or CmsDigestAlgorithm.Unknown);
            try
            {
                var length = PdfMacTokenWriter.Length(algorithm, attached);
                var content = data.AsSpan(0, CmsDigests.Length(algorithm));
                var signature = attached ? content : default;
                var token = PdfMacTokenWriter.Create(data, salt, algorithm, content, signature);
                var result = PdfMacTokenReader.Verify(token, data, salt);
                return permitted && token.Length == length && result.Status == PdfMacTokenStatus.Valid && result.Digest == algorithm
                    && result.HasSignatureDigest == attached && CryptographicOperations.FixedTimeEquals(content, token.AsSpan(result.DataDigest))
                    && (!attached || CryptographicOperations.FixedTimeEquals(signature, token.AsSpan(result.SignatureDigest)));
            }
            catch (ArgumentException exception)
            {
                return !permitted && exception.ParamName == "digest";
            }
            catch (CryptographicException)
            {
                return permitted && CmsDigests.Status(algorithm) == CmsDigestStatus.NotAvailable;
            }
        });

    /// <summary>Each authenticated field must have its own prescribed length.</summary>
    [Test]
    public void RefusesIncorrectFieldLengths() =>
        Gen.Select(Gen.Byte.Array[PdfMacKeys.SaltLength], Gen.Bool, Gen.Bool).Sample(static (bytes, shortSalt, shortData) =>
        {
            var salt = shortSalt ? bytes.AsSpan(1) : bytes;
            var data = shortData ? bytes.AsSpan(1) : bytes;
            try
            {
                _ = PdfMacTokenWriter.Create(bytes, salt, CmsDigestAlgorithm.Sha256, data, bytes.AsSpan(1));
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        });
}
