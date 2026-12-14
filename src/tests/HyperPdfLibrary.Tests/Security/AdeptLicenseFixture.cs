// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>A signed ADEPT licence for a synthetic publication.</summary>
/// <param name="Rights">The complete licence XML.</param>
/// <param name="SignerPin">The test signer's certificate fingerprint.</param>
/// <param name="Account">The fixture account UUID.</param>
/// <param name="Publication">The fixture publication UUID.</param>
internal sealed record AdeptLicenseFixture(string Rights, string SignerPin, Guid Account, Guid Publication)
{
    /// <summary>The namespace of the synthetic licence.</summary>
    private const string Namespace = "http://ns.adobe.com/adept";

    /// <summary>The issuer name allowed by the legacy profile.</summary>
    private const string Issuer = "https://nasigningservice.adobe.com/licensesign";

    /// <summary>Creates a licence with the requested signed display policy.</summary>
    /// <param name="display">The display grant XML.</param>
    /// <returns>The licence and its independently generated signer information.</returns>
    internal static AdeptLicenseFixture Create(string display)
    {
        var account = Guid.NewGuid();
        var publication = Guid.NewGuid();
        var token = $"""
            <licenseToken xmlns="{Namespace}">
              <user>urn:uuid:{account:D}</user>
              <resource>urn:uuid:{publication:D}</resource>
              <licenseURL>{Issuer}</licenseURL>
              <permissions>{display}<excerpt><count max="6" initial="6"/></excerpt><print/></permissions>
            </licenseToken>
            """;
        using var key = RSA.Create();
        var request = new CertificateRequest("CN=ADEPT test issuer", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));
        var signature = Convert.ToBase64String(Sign(key, token));
        var signedToken = token.Replace("</licenseToken>", $"<signature>{signature}</signature></licenseToken>", StringComparison.Ordinal);
        var rights = $"""
            <rights xmlns="{Namespace}">
              {signedToken}
              <licenseServiceInfo><licenseURL>{Issuer}</licenseURL><certificate>{Convert.ToBase64String(certificate.RawData)}</certificate></licenseServiceInfo>
            </rights>
            """;
        return new(rights, certificate.GetCertHashString(HashAlgorithmName.SHA256), account, publication);
    }

    /// <summary>Signs synthetic XML using the bare digest format used by ADEPT.</summary>
    /// <param name="key">The temporary test key.</param>
    /// <param name="token">The unsigned licence token.</param>
    /// <returns>The padded RSA signature.</returns>
    internal static byte[] Sign(RSA key, string token)
    {
        using var input = new StringReader(token);
        using var xml = XmlReader.Create(input);
        _ = xml.MoveToContent();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        _ = AdeptLicenseSignature.ReadElement(hash, xml, CancellationToken.None);
        return SignBlock(key, Block(key, hash.GetHashAndReset()));
    }

    /// <summary>Makes the padded block a signature holds, with a zero byte first so it is as long as the modulus.</summary>
    /// <param name="key">The key.</param>
    /// <param name="digest">The digest.</param>
    /// <returns>The block: zero, one, 0xFF padding, zero and the digest.</returns>
    internal static byte[] Block(RSA key, byte[] digest)
    {
        const byte padding = 0xff;
        const int paddingStart = 2;
        var block = new byte[key.ExportParameters(false).Modulus!.Length];
        block[1] = 1;
        var separator = block.Length - digest.Length - 1;
        block.AsSpan(paddingStart, separator - paddingStart).Fill(padding);
        digest.CopyTo(block.AsSpan(separator + 1));
        return block;
    }

    /// <summary>Applies the private key to a block.</summary>
    /// <param name="key">The key.</param>
    /// <param name="block">A block smaller than the modulus.</param>
    /// <returns>The signature, as long as the modulus.</returns>
    internal static byte[] SignBlock(RSA key, byte[] block)
    {
        var parameters = key.ExportParameters(true);
        var value = BigInteger.ModPow(new(block, true, true), new(parameters.D!, true, true), new(parameters.Modulus!, true, true));
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var signature = new byte[parameters.Modulus!.Length];
        bytes.CopyTo(signature.AsSpan(signature.Length - bytes.Length));
        return signature;
    }

    /// <summary>Builds a minimal PDF containing this licence.</summary>
    /// <param name="bookId">The UUID declared by the encryption dictionary.</param>
    /// <returns>The synthetic PDF bytes.</returns>
    internal byte[] BuildPdf(Guid bookId)
    {
        const int catalog = 1;
        const int encryption = 2;
        const int size = 3;
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionMode.Compress, leaveOpen: true))
        {
            deflate.Write(Encoding.UTF8.GetBytes(Rights));
        }

        var license = Convert.ToBase64String(compressed.ToArray());
        return new RawPdf()
            .Object(catalog, "<< /Type /Catalog >>")
            .Object(encryption, $"<< /Filter /EBX_HANDLER /EBX_BOOKID (urn:uuid:{bookId:D}) /ADEPT_LICENSE ({license}) >>")
            .Table(size, "/Root 1 0 R /Encrypt 2 0 R")
            .ToArray();
    }
}
