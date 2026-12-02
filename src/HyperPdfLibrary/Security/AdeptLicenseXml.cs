// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace HyperPdfLibrary.Security;

/// <summary>Reads a signed ADEPT publication licence without reading protected content.</summary>
internal sealed class AdeptLicenseXml
{
    /// <summary>The ADEPT namespace.</summary>
    private const string Namespace = "http://ns.adobe.com/adept";

    /// <summary>The licence service that signs the supported profile.</summary>
    private const string Issuer = "https://nasigningservice.adobe.com/licensesign";

    /// <summary>The largest supported decompressed licence in XML characters.</summary>
    private const int MaxXmlCharacters = 4_194_304;

    /// <summary>The XML stream.</summary>
    private readonly XmlReader _reader;

    /// <summary>Stops XML processing.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The embedded signer certificate.</summary>
    private string? _certificate;

    /// <summary>The issuer in the unsigned service metadata.</summary>
    private string? _serviceIssuer;

    /// <summary>The issuer in the signed publication token.</summary>
    private string? _tokenIssuer;

    /// <summary>The account identifier in the signed token.</summary>
    private string? _account;

    /// <summary>The publication identifier in the signed token.</summary>
    private string? _publication;

    /// <summary>The signature for the token, omitted from the digest.</summary>
    private string? _signature;

    /// <summary>The digest of the signed token.</summary>
    private byte[]? _digest;

    /// <summary>Whether the document contained service metadata.</summary>
    private bool _hasService;

    /// <summary>Whether the signed token contained a permissions element.</summary>
    private bool _hasPermissions;

    /// <summary>The number of signed display elements.</summary>
    private int _displayCount;

    /// <summary>Whether the display element declared conditions.</summary>
    private bool _displayHasConditions;

    /// <summary>Whether an excerpt rule is present.</summary>
    private bool _hasExcerpt;

    /// <summary>Whether a print rule is present.</summary>
    private bool _hasPrint;

    /// <summary>Initializes a new instance of the <see cref="AdeptLicenseXml"/> class.</summary>
    /// <param name="reader">The licence XML reader.</param>
    /// <param name="cancellationToken">Stops XML processing.</param>
    private AdeptLicenseXml(XmlReader reader, CancellationToken cancellationToken)
    {
        _reader = reader;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Verifies the signed licence and binds it to the PDF publication.</summary>
    /// <param name="source">The bounded licence XML source.</param>
    /// <param name="publication">The UUID declared by the PDF.</param>
    /// <param name="signerPin">The trusted signer certificate fingerprint.</param>
    /// <param name="cancellationToken">Stops reading the licence.</param>
    /// <returns>The signed licence metadata.</returns>
    internal static PdfAdeptLicense Read(Stream source, Guid publication, string signerPin, CancellationToken cancellationToken)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXmlCharacters };
        using var reader = XmlReader.Create(source, settings);
        var xml = new AdeptLicenseXml(reader, cancellationToken);
        xml.ReadRights();
        return xml.Verify(publication, signerPin);
    }

    /// <summary>Validates the signer pin before importing its public key.</summary>
    /// <param name="signerPin">The trusted certificate fingerprint.</param>
    /// <param name="encodedCertificate">The base64 certificate.</param>
    /// <param name="digest">The ADEPT token digest.</param>
    /// <param name="signature">The base64 token signature.</param>
    /// <exception cref="PdfException">The signer is untrusted or the signature is invalid.</exception>
    private static void VerifySignature(string signerPin, string encodedCertificate, byte[] digest, string signature)
    {
        var certificateBytes = Convert.FromBase64String(encodedCertificate);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificateBytes), Convert.FromHexString(signerPin)))
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence signer is untrusted.");
        }

        using var certificate = X509CertificateLoader.LoadCertificate(certificateBytes);
        using var key = certificate.GetRSAPublicKey();
        if (key is null || !AdeptLicenseSignature.Verify(key, digest, Convert.FromBase64String(signature)))
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence signature is invalid.");
        }
    }

    /// <summary>Reads the outer rights document with one token and one service description.</summary>
    /// <exception cref="PdfException">The expected licence elements are missing or repeated.</exception>
    private void ReadRights()
    {
        if (!_reader.IsStartElement("rights", Namespace) || _reader.IsEmptyElement)
        {
            throw new PdfException(PdfError.Security, "The ADEPT rights document is missing.");
        }

        _reader.ReadStartElement();
        while (_reader.MoveToContent() == XmlNodeType.Element)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (_reader.IsStartElement("licenseToken", Namespace))
            {
                ReadToken();
            }
            else if (_reader.IsStartElement("licenseServiceInfo", Namespace))
            {
                ReadService();
            }
            else
            {
                _reader.Skip();
            }
        }

        _reader.ReadEndElement();
        _ = _reader.MoveToContent();
    }

    /// <summary>Reads the signed token, projecting fields as they enter the digest.</summary>
    /// <exception cref="PdfException">The token is empty or repeated.</exception>
    private void ReadToken()
    {
        if (_digest is not null || _reader.IsEmptyElement)
        {
            throw new PdfException(PdfError.Security, "Expected one non-empty ADEPT licence token.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        AdeptLicenseSignature.AppendStart(hash, _reader);
        _reader.ReadStartElement();
        while (_reader.MoveToContent() == XmlNodeType.Element)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            ReadTokenField(hash);
        }

        _reader.ReadEndElement();
        AdeptLicenseSignature.AppendEnd(hash);
        _digest = hash.GetHashAndReset();
    }

    /// <summary>Reads a direct child of the signed token.</summary>
    /// <param name="hash">The ongoing token digest.</param>
    private void ReadTokenField(IncrementalHash hash)
    {
        switch (_reader.NamespaceURI == Namespace ? _reader.LocalName : string.Empty)
        {
            case "user":
            {
                _account = ReadUniqueText(_account, hash);
                break;
            }

            case "resource":
            {
                _publication = ReadUniqueText(_publication, hash);
                break;
            }

            case "licenseURL":
            {
                _tokenIssuer = ReadUniqueText(_tokenIssuer, hash);
                break;
            }

            case "signature":
            {
                _signature = ReadUniqueText(_signature, null);
                break;
            }

            case "permissions":
            {
                ReadPermissions(hash);
                break;
            }

            default:
            {
                _ = AdeptLicenseSignature.ReadElement(hash, _reader, _cancellationToken);
                break;
            }
        }
    }

    /// <summary>Records the supported permissions without interpreting usage quotas or timed grants.</summary>
    /// <param name="hash">The ongoing token digest.</param>
    /// <exception cref="PdfException">The token contains more than one permissions element.</exception>
    private void ReadPermissions(IncrementalHash hash)
    {
        if (_hasPermissions)
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence repeats its permissions.");
        }

        _hasPermissions = true;
        _displayHasConditions = _reader.HasAttributes;
        if (_reader.IsEmptyElement)
        {
            _ = AdeptLicenseSignature.ReadElement(hash, _reader, _cancellationToken);
            return;
        }

        AdeptLicenseSignature.AppendStart(hash, _reader);
        _reader.ReadStartElement();
        while (_reader.MoveToContent() == XmlNodeType.Element)
        {
            var name = _reader.NamespaceURI == Namespace ? _reader.LocalName : string.Empty;
            var hasContent = AdeptLicenseSignature.ReadElement(hash, _reader, _cancellationToken);
            if (name == "display")
            {
                _displayCount++;
                _displayHasConditions |= hasContent;
            }

            _hasExcerpt |= name == "excerpt";
            _hasPrint |= name == "print";
        }

        _reader.ReadEndElement();
        AdeptLicenseSignature.AppendEnd(hash);
    }

    /// <summary>Reads the issuer and certificate attached outside the signed token.</summary>
    /// <exception cref="PdfException">The service record is empty or repeated.</exception>
    private void ReadService()
    {
        if (_hasService || _reader.IsEmptyElement)
        {
            throw new PdfException(PdfError.Security, "Expected one non-empty ADEPT licence service record.");
        }

        _hasService = true;
        _reader.ReadStartElement();
        while (_reader.MoveToContent() == XmlNodeType.Element)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (_reader.IsStartElement("certificate", Namespace))
            {
                _certificate = ReadUniqueText(_certificate, null);
            }
            else if (_reader.IsStartElement("licenseURL", Namespace))
            {
                _serviceIssuer = ReadUniqueText(_serviceIssuer, null);
            }
            else
            {
                _reader.Skip();
            }
        }

        _reader.ReadEndElement();
    }

    /// <summary>Reads a scalar field and refuses a duplicate.</summary>
    /// <param name="previous">The value if the field was already seen.</param>
    /// <param name="hash">The token digest for a signed field.</param>
    /// <returns>The contents of the field.</returns>
    /// <exception cref="PdfException">The field occurred twice.</exception>
    private string ReadUniqueText(string? previous, IncrementalHash? hash)
    {
        if (previous is not null)
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence repeats a scalar field.");
        }

        if (hash is null)
        {
            return _reader.ReadElementContentAsString();
        }

        AdeptLicenseSignature.AppendStart(hash, _reader);
        var text = _reader.ReadElementContentAsString();
        if (!string.IsNullOrWhiteSpace(text))
        {
            AdeptLicenseSignature.AppendText(hash, text);
        }

        AdeptLicenseSignature.AppendEnd(hash);
        return text;
    }

    /// <summary>Checks trust, integrity and publication binding before releasing metadata.</summary>
    /// <param name="publication">The publication UUID in the PDF encryption dictionary.</param>
    /// <param name="signerPin">The trusted certificate fingerprint.</param>
    /// <returns>The signed metadata.</returns>
    /// <exception cref="PdfException">The licence is invalid or belongs to a different publication.</exception>
    private PdfAdeptLicense Verify(Guid publication, string signerPin)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_digest is null || _signature is null || !_hasPermissions || _tokenIssuer != Issuer || _serviceIssuer != Issuer || _certificate is null)
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence is incomplete or uses an unsupported issuer.");
        }

        VerifySignature(signerPin, _certificate, _digest, _signature);
        var signedPublication = PdfAdeptLicense.ParseIdentifier(_publication);
        if (signedPublication != publication)
        {
            throw new PdfException(PdfError.Security, "The ADEPT licence is for a different PDF publication.");
        }

        return new(PdfAdeptLicense.ParseIdentifier(_account), signedPublication, _displayCount == 1 && !_displayHasConditions, _hasExcerpt, _hasPrint);
    }
}
