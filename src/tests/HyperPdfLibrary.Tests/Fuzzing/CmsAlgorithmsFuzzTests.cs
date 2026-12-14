// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks algorithm selection using the registered AES and SEC 1 arc numbers.</summary>
public sealed class CmsAlgorithmsFuzzTests
{
    /// <summary>AES-CBC and key wrap occupy different arcs for the same key size.</summary>
    [Test]
    public void AesArcsSelectTheRegisteredKeySize() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (arc, prefix) =>
        {
            byte[] oid = [.. CmsOids.AesPrefix, arc];
            if (!prefix)
            {
                oid[0] ^= 1;
            }

            var cbc = arc switch { 0x02 => CmsAlgorithms.Aes128KeyLength, 0x16 => CmsAlgorithms.Aes192KeyLength, 0x2A => CmsAlgorithms.Aes256KeyLength, _ => 0 };
            var wrap = arc switch { 0x05 => CmsAlgorithms.Aes128KeyLength, 0x19 => CmsAlgorithms.Aes192KeyLength, 0x2D => CmsAlgorithms.Aes256KeyLength, _ => 0 };
            return CmsAlgorithms.AesCbcKeyLength(oid) == (prefix ? cbc : 0) && CmsAlgorithms.AesWrapKeyLength(oid) == (prefix ? wrap : 0)
                && CmsAlgorithms.AesWrapKeyLength(CmsOids.AesPrefix) == 0;
        });

    /// <summary>Standard and cofactor schemes select the same digest but retain distinct key-agreement modes.</summary>
    [Test]
    public void KeyAgreementSchemesDistinguishTheMode() =>
        Gen.Select(Gen.OneOf((byte)0, (byte)1, (byte)0x02, (byte)0x03, byte.MaxValue), Gen.Bool, Gen.Bool).Sample(static (arc, cofactor, legacy) =>
        {
            var prefix = cofactor ? CmsOids.CofactorDhPrefix : CmsOids.StandardDhPrefix;
            var legacyOid = cofactor ? CmsOids.CofactorDhSha1 : CmsOids.StandardDhSha1;
            var oid = legacy ? legacyOid.ToArray() : [.. prefix, arc];
            var expected = legacy ? HashAlgorithmName.SHA1 : arc switch { 1 => HashAlgorithmName.SHA256, 0x02 => HashAlgorithmName.SHA384, 0x03 => HashAlgorithmName.SHA512, _ => default };
            return CmsAlgorithms.KeyDerivationHash(oid, out var mode) == expected && mode == (cofactor && (legacy || arc < 0x80));
        });

    /// <summary>Explicit curves and unlisted named curves do not qualify for the cofactor-one shortcut.</summary>
    [Test]
    public void RecognizesOnlyTheRegisteredCofactorOneCurves() =>
        Gen.OneOf("1.2.840.10045.3.1.7", "1.3.132.0.33", "1.3.132.0.34", "1.3.132.0.35", "1.3.132.0.10", "1.3.36.3.3.2.8.1.1.7", "1.3.36.3.3.2.8.1.1.11", "1.3.36.3.3.2.8.1.1.13").Sample(static oid =>
                CmsAlgorithms.IsCofactorOne(ECCurve.CreateFromValue(oid)) && !CmsAlgorithms.IsCofactorOne(ECCurve.CreateFromValue($"{oid}.1")) && !CmsAlgorithms.IsCofactorOne(default));
}
