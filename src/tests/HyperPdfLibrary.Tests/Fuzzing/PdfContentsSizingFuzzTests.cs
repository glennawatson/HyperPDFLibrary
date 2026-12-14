// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks signature reservation arithmetic against whole-octet key sizes and platform-reported keys.</summary>
public sealed class PdfContentsSizingFuzzTests
{
    /// <summary>The CMS overhead for a bare signature.</summary>
    private const int Envelope = 768;

    /// <summary>A dynamic estimate is sampled only once. Zero and negative estimates use the default, not a zero reservation.</summary>
    [Test]
    public void TimestampEstimateIsASnapshot() =>
        Gen.Int.Sample(static estimate =>
        {
            const int DefaultEstimate = 8192;
            var client = new EstimateClient(estimate);
            return PdfContentsSizing.TimestampSize(null) == 0 && PdfContentsSizing.TimestampSize(client) == (estimate > 0 ? estimate : DefaultEstimate) && client.Reads == 1;
        });

    /// <summary>Hex delimiters, two digits per byte and alignment must all fit in a managed PDF byte buffer.</summary>
    [Test]
    public void RoundingRespectsTheLargestRepresentableReservation() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, negative) =>
        {
            const int Alignment = 64;
            const int HexDigits = 2;
            const int Delimiters = 2;
            var limit = (Array.MaxLength - Delimiters) / HexDigits / Alignment * Alignment;
            var valid = limit - extra;
            var rounded = PdfContentsSizing.RoundUp(valid);
            try
            {
                _ = PdfContentsSizing.RoundUp(negative ? -1L - extra : (long)limit + extra + 1);
                return false;
            }
            catch (PdfException exception)
            {
                return exception.Error == PdfError.Format && rounded >= valid && rounded - valid < Alignment && rounded % Alignment == 0 && rounded <= limit;
            }
        });

    /// <summary>The modulus is a bit string; the signature needs a whole octet even for a one-bit remainder.</summary>
    [Test]
    public void RsaEstimatesRoundBitsUpBeforeAlignment() =>
        Gen.Select(Gen.UShort, Gen.Byte).Sample(static (bits, extra) =>
        {
            const int BitsPerByte = 8;
            var width = bits + 1;
            var key = new PdfSignerCertificate([], default, default, default, PdfSignerKeyKind.Rsa, default, width);
            var actual = PdfContentsSizing.Estimate([], key, 0, false, extra);
            return actual == PdfContentsSizing.RoundUp(Envelope + ((width - 1) / BitsPerByte) + 1 + extra);
        });

    /// <summary>Reading a known key size from the certificate or asking the platform must make the same reservation.</summary>
    [Test]
    public void PlatformFallbackAgreesWithParsedKeySizes()
    {
        using var rsa = new TestTimestampAuthority(PdfSigning.SigningTime);
        using var ec = EcSignatures.Certificate("p521.crt");
        using var edwards = EcSignatures.Certificate("ed25519.crt");
        var keys = new[] { PdfSignerCertificate.Read(rsa.Certificate.RawData), PdfSignerCertificate.Read(ec.RawData), PdfSignerCertificate.Read(edwards.RawData) };
        Gen.Select(Gen.OneOf(keys), Gen.Bool, Gen.Byte).Sample(static (key, mac, extra) =>
        {
            var original = PdfContentsSizing.Estimate([key.Der], key, extra, mac, extra);
            return original > key.Der.Length && original == PdfContentsSizing.Estimate([key.Der], key with { KeyBits = 0 }, extra, mac, extra);
        });
    }

    /// <summary>Represents a timestamp provider that refreshes its estimate after it is read.</summary>
    /// <param name="estimate">The first estimated size.</param>
    private sealed class EstimateClient(int estimate) : IPdfTimestampClient
    {
        /// <inheritdoc/>
        public int EstimatedTokenSize
        {
            get
            {
                Reads++;
                return Reads == 1 ? estimate : 0;
            }
        }

        /// <summary>Gets how often the client was consulted.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public ValueTask<byte[]> TimestampAsync(ReadOnlyMemory<byte> hash, PdfDigestMethod digest, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Estimating a reservation does not request a timestamp.");
    }
}
