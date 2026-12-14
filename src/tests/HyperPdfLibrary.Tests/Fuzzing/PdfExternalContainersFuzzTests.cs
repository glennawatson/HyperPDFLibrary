// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks external CMS containers before and after attaching a timestamp.</summary>
public sealed class PdfExternalContainersFuzzTests
{
    /// <summary>The number of containers signed in one run.</summary>
    private const int Samples = 8;

    /// <summary>The timestamp is unsigned: it must not change the signature it timestamps.</summary>
    /// <param name="cancellationToken">Cancels timestamp creation.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task TimestampPreservesSignedBytes(CancellationToken cancellationToken)
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var container = await issuer.TimestampAsync(bytes, cancellationToken);
                var signature = PdfExternalContainers.SignatureValue(container);
                var stamp = await issuer.TimestampAsync(signature, cancellationToken);
                var amended = PdfExternalContainers.AddTimestamp(container, stamp);
                var decoded = new SignedCms();
                decoded.Decode(amended);
                decoded.CheckSignature(true);
                var attributes = decoded.SignerInfos[0].UnsignedAttributes;
                await Assert.That(attributes.Count).IsEqualTo(1);
                var attribute = attributes[0];
                await Assert.That(attribute.Oid!.Value).IsEqualTo("1.2.840.113549.1.9.16.2.14");
                await Assert.That(attribute.Values[0].RawData).IsEquivalentTo(stamp);
                await Assert.That(PdfExternalContainers.SignatureValue(amended)).IsEquivalentTo(signature);
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Both operations distinguish a certificate-only collection from a container that could not be decoded.</summary>
    [Test]
    public void BothOperationsDistinguishAMissingSigner()
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        var certificates = new X509Certificate2Collection(issuer.Certificate).Export(X509ContentType.Pkcs7)!;
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample((bytes, hasCertificate, timestamp) =>
        {
            var container = hasCertificate ? certificates : [0, .. bytes];
            try
            {
                _ = timestamp ? PdfExternalContainers.AddTimestamp(container, []) : PdfExternalContainers.SignatureValue(container);
                return false;
            }
            catch (PdfException ex)
            {
                return hasCertificate ? ex.Error == PdfError.Format && ex.InnerException is null : ex.InnerException is System.Security.Cryptography.CryptographicException;
            }
        });
    }
}
