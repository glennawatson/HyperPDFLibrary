// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF digest names and corresponding CMS object identifiers.</summary>
public sealed class PdfDigestMethodsFuzzTests
{
    /// <summary>Known names must match exactly and independently identify the same method as the CMS algorithm.</summary>
    [Test]
    public void NamesAndOidsIdentifyTheSameHash() =>
        Gen.Byte.Sample(static suffix =>
        {
            var names = new PdfNameTable();
            foreach (var method in Enum.GetValues<PdfDigestMethod>())
            {
                var spelling = method.ToString().ToUpperInvariant().Replace('_', '-');
                if (PdfDigestMethods.FromName(names.Intern(spelling), names) != method || PdfDigestMethods.FromName(names.Intern($"{spelling}{suffix}"), names) != PdfDigestMethod.Unknown)
                {
                    return false;
                }
            }

            return PdfDigestMethods.FromName(default, names) == PdfDigestMethod.Unknown && PdfDigestMethods.FromOid(null) == PdfDigestMethod.Unknown
                && PdfDigestMethods.FromOid(CmsDigests.Sha1Oid) == PdfDigestMethod.Sha1 && PdfDigestMethods.FromOid(CmsDigests.Sha256Oid) == PdfDigestMethod.Sha256
                && PdfDigestMethods.FromOid(CmsDigests.Sha384Oid) == PdfDigestMethod.Sha384 && PdfDigestMethods.FromOid(CmsDigests.Sha512Oid) == PdfDigestMethod.Sha512
                && PdfDigestMethods.FromOid(CmsDigests.Sha3_256Oid) == PdfDigestMethod.Sha3_256 && PdfDigestMethods.FromOid(CmsDigests.Sha3_384Oid) == PdfDigestMethod.Sha3_384
                && PdfDigestMethods.FromOid(CmsDigests.Sha3_512Oid) == PdfDigestMethod.Sha3_512 && PdfDigestMethods.FromOid(CmsDigests.Shake256LenOid) == PdfDigestMethod.Shake256;
        });
}
