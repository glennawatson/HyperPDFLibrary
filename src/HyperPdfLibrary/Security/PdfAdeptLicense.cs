// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Text;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Xml;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Security;

/// <summary>Verified licence metadata from an Adobe ADEPT PDF.</summary>
[DebuggerDisplay("ADEPT licence for {PublicationId}")]
public sealed class PdfAdeptLicense
{
    /// <summary>The largest supported base64 licence field in bytes.</summary>
    private const int MaxEncodedLicenseBytes = 4_194_304;

    /// <summary>The prefix of ADEPT account and publication identifiers.</summary>
    private const string IdentifierPrefix = "urn:uuid:";

    /// <summary>The Adobe North American licence signer certificate SHA-256 fingerprint.</summary>
    private const string SigningCertificatePin = "8CBBB7C49388767D7D895F9EFD32EF592E39E6DC40FBC561155B36D6A1419C09";

    /// <summary>Initializes a new instance of the <see cref="PdfAdeptLicense"/> class.</summary>
    /// <param name="accountId">The signed account UUID.</param>
    /// <param name="publicationId">The signed publication UUID.</param>
    /// <param name="hasPlainDisplayGrant">Whether the display element carries no conditions of its own.</param>
    /// <param name="hasExcerptRule">Whether an excerpt rule is present.</param>
    /// <param name="hasPrintRule">Whether a print rule is present.</param>
    internal PdfAdeptLicense(Guid accountId, Guid publicationId, bool hasPlainDisplayGrant, bool hasExcerptRule, bool hasPrintRule)
    {
        AccountId = accountId;
        PublicationId = publicationId;
        HasPlainDisplayGrant = hasPlainDisplayGrant;
        HasExcerptRule = hasExcerptRule;
        HasPrintRule = hasPrintRule;
    }

    /// <summary>Gets the account UUID in the signed licence.</summary>
    public Guid AccountId { get; }

    /// <summary>Gets the signed publication UUID, checked against the PDF's encryption dictionary.</summary>
    public Guid PublicationId { get; }

    /// <summary>Gets whether the signed display grant has no conditions of its own.</summary>
    public bool HasPlainDisplayGrant { get; }

    /// <summary>Gets whether the signed permissions contain an excerpt rule.</summary>
    public bool HasExcerptRule { get; }

    /// <summary>Gets whether the signed permissions contain a print rule.</summary>
    public bool HasPrintRule { get; }

    /// <summary>Verifies the embedded licence from the supported Adobe signer without opening protected pages.</summary>
    /// <param name="path">The PDF file.</param>
    /// <param name="cancellationToken">Cancels licence inspection.</param>
    /// <returns>Signed metadata for use in account and device authorisation.</returns>
    /// <exception cref="PdfException">The PDF has no supported, valid licence, or its structure is damaged.</exception>
    /// <exception cref="IOException">The PDF could not be read.</exception>
    /// <exception cref="OperationCanceledException">Inspection was cancelled.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PdfAdeptLicense Read(string path, CancellationToken cancellationToken) => Read(path, SigningCertificatePin, cancellationToken);

    /// <summary>Verifies the licence in a PDF file with a specified signer pin.</summary>
    /// <param name="path">The PDF file.</param>
    /// <param name="signerPin">The SHA-256 certificate fingerprint.</param>
    /// <param name="cancellationToken">Cancels licence inspection.</param>
    /// <returns>The signed metadata.</returns>
    /// <exception cref="PdfException">The PDF or licence is invalid.</exception>
    internal static PdfAdeptLicense Read(string path, string signerPin, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var source = StreamPdfByteSource.Open(path);
        return Read(source, signerPin, cancellationToken);
    }

    /// <summary>Verifies the licence in a PDF byte source with a specified signer pin.</summary>
    /// <param name="source">The caller-owned PDF source.</param>
    /// <param name="signerPin">The SHA-256 certificate fingerprint.</param>
    /// <param name="cancellationToken">Cancels licence inspection.</param>
    /// <returns>The signed metadata.</returns>
    /// <exception cref="PdfException">The PDF or licence is invalid.</exception>
    internal static PdfAdeptLicense Read(PdfByteSource source, string signerPin, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = PdfOpenContext.Create(PdfOpenOptions.Default with { Recovery = false }, cancellationToken);
        using var store = new PdfObjectStore(source, false, new XrefTable()) { Context = context };
        StoreOpening.ReadHeader(store, false);
        StoreOpening.ReadStructure(store);
        var encrypt = store.Trailer.GetDictionary(KnownName.Encrypt);
        if (encrypt is null || !store.Names.NameEquals(encrypt.GetName(KnownName.Filter), "EBX_HANDLER"u8))
        {
            throw new PdfException(PdfError.Security, "This PDF has no ADEPT encryption dictionary.");
        }

        var publication = ParseIdentifier(encrypt.GetText(store.Names.Intern("EBX_BOOKID"u8)));
        var compressed = DecodeLicense(encrypt.GetStringBytes(store.Names.Intern("ADEPT_LICENSE"u8)));

        // Damaged data may also arrive as ZLibException, an IOException; the licence is already in memory.
        using var data = new MemoryStream(compressed, writable: false);
        using var xml = new DeflateStream(data, CompressionMode.Decompress);
        try
        {
            return AdeptLicenseXml.Read(xml, publication, signerPin, cancellationToken);
        }
        catch (Exception exception) when (exception is XmlException or FormatException or CryptographicException or InvalidDataException or IOException)
        {
            throw new PdfException(PdfError.Security, "The embedded ADEPT licence is malformed.");
        }
    }

    /// <summary>Reads a non-empty UUID from an ADEPT identifier.</summary>
    /// <param name="value">The complete account or publication identifier.</param>
    /// <returns>The UUID in the identifier.</returns>
    /// <exception cref="PdfException">The identifier is missing or malformed.</exception>
    internal static Guid ParseIdentifier(string? value)
    {
        if (value is null || !value.StartsWith(IdentifierPrefix, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(value.AsSpan(IdentifierPrefix.Length), "D", out var id) || id == Guid.Empty)
        {
            throw new PdfException(PdfError.Security, "The ADEPT account or publication identifier is invalid.");
        }

        return id;
    }

    /// <summary>Decodes the size-limited base64 licence.</summary>
    /// <param name="text">The raw PDF string bytes.</param>
    /// <returns>The compressed licence.</returns>
    /// <exception cref="PdfException">The licence is missing or malformed.</exception>
    private static byte[] DecodeLicense(ReadOnlySpan<byte> text)
    {
        if (text.IsEmpty || text.Length > MaxEncodedLicenseBytes || !Base64.IsValid(text, out var length))
        {
            throw new PdfException(PdfError.Security, "The embedded ADEPT licence is missing or malformed.");
        }

        // IsValid accepted the text and gave its exact decoded length, so decoding it cannot fail.
        var compressed = new byte[length];
        _ = Base64.DecodeFromUtf8(text, compressed, out _, out _);
        return compressed;
    }
}
