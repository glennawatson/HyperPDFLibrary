// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks hashing of detached PDF byte ranges against hashing their concatenation.</summary>
public sealed class PdfSigningDigestsFuzzTests
{
    /// <summary>A digest eligible for signing names the same algorithm in PDF and CMS. Deprecated digests are read but not advertised for signing.</summary>
    [Test]
    public void SignatureNamesIdentifyTheCmsDigest() =>
        Gen.OneOf(Gen.Enum<PdfDigestMethod>(), Gen.Byte.Select(static value => (PdfDigestMethod)value)).Sample(
            static method =>
            {
                var digest = PdfSigningDigests.ToCms(method);
                var name = PdfSigningDigests.Name(method);
                var display = PdfSigningDigests.DisplayName(method);
                if (digest == CmsDigestAlgorithm.Unknown)
                {
                    return name.Length == 0 && display == "an unsupported digest" && !PdfSigningDigests.IsSha3Family(method);
                }

                var table = new PdfNameTable();
                return PdfDigestMethods.FromName(table.Intern(name), table) == method && PdfDigestMethods.FromOid(CmsDigests.Oid(digest)) == method
                    && (display == name || display.Replace("-", string.Empty, StringComparison.Ordinal) == name)
                    && PdfSigningDigests.IsSha3Family(method) == (name.StartsWith("SHA3-", StringComparison.Ordinal) || name == "SHAKE256");
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Each digest sees exactly the supplied ranges and never retains bytes from an earlier failed hash.</summary>
    /// <param name="cancellationToken">Cancels hashing.</param>
    [Test]
    public void SplittingTheMessageDoesNotChangeItsHash(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.UInt, Gen.Bool).Sample(
            (bytes, position, close) =>
            {
                var split = (int)(position % ((uint)bytes.Length + 1));
                var pool = new ScratchPools();
                try
                {
                    if (close)
                    {
                        pool.Close();
                    }

                    Span<byte> expected = stackalloc byte[CmsDigests.MaxLength];
                    Span<byte> actual = stackalloc byte[CmsDigests.MaxLength];
                    foreach (var digest in Enum.GetValues<CmsDigestAlgorithm>())
                    {
                        var size = CmsDigests.Hash(digest, bytes, expected);
                        var written = PdfSigningDigests.Hash(digest, bytes.AsSpan(0, split), bytes.AsSpan(split), actual, pool, cancellationToken);
                        if (written != size || !expected[..size].SequenceEqual(actual[..written]))
                        {
                            return false;
                        }
                    }

                    try
                    {
                        _ = PdfSigningDigests.Hash(CmsDigestAlgorithm.Sha256, bytes, bytes, [], pool, cancellationToken);
                        return false;
                    }
                    catch (ArgumentException)
                    {
                        var written = PdfSigningDigests.Hash(CmsDigestAlgorithm.Sha256, [], bytes, actual, pool, cancellationToken);
                        var size = CmsDigests.Hash(CmsDigestAlgorithm.Sha256, bytes, expected);
                        return size == written && expected[..size].SequenceEqual(actual[..written]);
                    }
                }
                finally
                {
                    pool.Close();
                }
            },
            iter: FuzzInputs.CombinedCases);
}
