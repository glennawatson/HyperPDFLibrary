// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks filter dispatch, diagnostics, decryption and decoded length hints.</summary>
public sealed class PdfStreamDecoderFuzzTests
{
    /// <summary>The key size for AES-GCM.</summary>
    private const int KeyLength = 32;

    /// <summary>The revision using AES-GCM.</summary>
    private const int Revision = 7;

    /// <summary>Identity filters pass through while unknown filters inside the limit are reported.</summary>
    [Test]
    public void UnknownNamesAndChainLimit() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var filters = new PdfArray(null);
            var unknown = PdfValue.FromName(KnownName.Page);
            var crypt = PdfValue.FromName(KnownName.Crypt);
            for (var i = 0; i < PdfLimits.MaxFilters; i++)
            {
                filters.Add(crypt);
            }

            filters.Add(unknown);
            var log = new List<PdfDiagnostic>();
            var context = new PdfOpenContext(log.Add, null, CancellationToken.None);
            var output = default(PooledBuffer);
            try
            {
                var chain = PdfValue.FromArray(filters);
                var source = new DecodeSource(context, 1, CancellationToken.None);
                _ = PdfStreamDecoder.Apply(bytes, chain, default, source, ref output);
                var capped = !PdfStreamDecoder.HasUnknownFilter(chain) && log.Exists(static item => item.Code == PdfDiagnosticCode.RecursionLimit);
                filters.SetAt(0, unknown);
                _ = PdfStreamDecoder.Apply(bytes, chain, default, source, ref output);
                return capped && output.WrittenSpan.SequenceEqual(bytes) && log.Exists(static item => item.Code == PdfDiagnosticCode.UnknownFilter)
                    && PdfStreamDecoder.HasUnknownFilter(chain) && PdfStreamDecoder.HasUnknownFilter(unknown) && !PdfStreamDecoder.HasUnknownFilter(default)
                    && !PdfStreamDecoder.HasUnknownFilter(crypt) && PdfStreamDecoder.IsKnownFilter(KnownName.DCT);
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>A recoverable cap keeps the decoded prefix and skips the remaining filters.</summary>
    [Test]
    public void GeneralLimitKeepsPrefix() =>
        Gen.Byte.Sample(static value =>
        {
            byte[] raw = [value, value];
            var encoded = default(PooledBuffer);
            var output = default(PooledBuffer);
            try
            {
                SpanFilterCoding.EncodeAsciiHex(raw, ref encoded, CancellationToken.None);
                var chain = PdfValue.FromArray(new(null, [PdfValue.FromName(KnownName.AHx), PdfValue.FromName(KnownName.DCT)]));
                var log = new List<PdfDiagnostic>();
                var source = new DecodeSource(new(log.Add, null, CancellationToken.None), 1, CancellationToken.None) { GeneralLimit = new(1, false) };
                var result = PdfStreamDecoder.Apply(encoded.WrittenSpan, chain, default, source, ref output);
                return result == PdfImageCodec.None && output.WrittenSpan.SequenceEqual([value]) && log.Single().Code == PdfDiagnosticCode.DecodeSizeCapped;
            }
            finally
            {
                encoded.Dispose();
                output.Dispose();
            }
        });

    /// <summary>Flate with a single filter, whether written as an array or a name, preserves the predicted sample bytes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void SingleFilterFormsAgree(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample((value, array) =>
        {
            var dictionary = new PdfDictionary(null);
            var flate = PdfValue.FromName(KnownName.Fl);
            dictionary.Set(KnownName.Filter, array ? PdfValue.FromArray(new(null, [flate])) : flate);
            dictionary.Set(KnownName.Width, PdfValue.FromInteger(1));
            dictionary.Set(KnownName.Height, PdfValue.FromInteger(1));
            dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
            var parameters = PdfValue.FromDictionary(new(null));
            dictionary.Set(KnownName.DecodeParms, array ? PdfValue.FromArray(new(null, [parameters])) : parameters);
            var compressed = default(PooledBuffer);
            var output = default(PooledBuffer);
            try
            {
                byte[] sample = [value];
                FlateFilter.Encode(sample, ref compressed);
                var context = new PdfOpenContext(null, null, true, false, 1, cancellationToken);
                var stream = new PdfStream(dictionary, compressed.ToArray());
                var codec = PdfStreamDecoder.Decode(stream, context, ref output, cancellationToken);
                return codec == PdfImageCodec.None && output.WrittenSpan.SequenceEqual([value]) && output.MaximumLength == 1;
            }
            finally
            {
                compressed.Dispose();
                output.Dispose();
            }
        });

    /// <summary>Clear, default and named crypt filters select their own stream keys and reject failed authentication.</summary>
    [Test]
    public void EncryptedStreamChoices() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, valid) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var filters = new PdfDictionary(null);
            var spec = new PdfDictionary(null);
            spec.Set(KnownName.CFM, PdfValue.FromName(KnownName.AESV4));
            filters.Set(KnownName.StdCF, PdfValue.FromDictionary(spec));
            var security = PdfSecurityHandler.CreateNew(new byte[KeyLength], Revision, new(CryptMethod.AesGcm, CryptMethod.AesGcm), 0, true, filters);
            doc.Objects.Security = security;
            var dictionary = new PdfDictionary(doc.Objects);
            var id = new PdfObjectId(1, 0);
            var encrypted = valid ? security.EncryptStream(id, bytes) : [];
            var stream = new PdfStream(dictionary, encrypted, 0, encrypted.Length, id, true);
            var expected = valid ? bytes : [];
            var defaultBytes = stream.DecodeToArray();
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.Crypt));
            var clearBytes = stream.DecodeToArray();
            var parms = new PdfDictionary(null);
            parms.Set(KnownName.Name, PdfValue.FromName(KnownName.StdCF));
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parms));
            return defaultBytes.AsSpan().SequenceEqual(expected) && clearBytes.AsSpan().SequenceEqual(encrypted) && stream.DecodeToArray().AsSpan().SequenceEqual(expected);
        });

    /// <summary>Without a security handler, the reader keeps the raw data regardless of ownership.</summary>
    [Test]
    public void NoHandlerPreservesStreamBytes() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var bare = new PdfStream(new(null), bytes, 0, bytes.Length, new(1, 0), true);
            var owned = new PdfStream(new(document.Objects), bytes, 0, bytes.Length, new(1, 0), true);
            var parms = new PdfDictionary(null);
            parms.Set(KnownName.EarlyChange, PdfValue.FromInteger(0));
            return bare.DecodeToArray().AsSpan().SequenceEqual(bytes) && owned.DecodeToArray().AsSpan().SequenceEqual(bytes)
                && PdfStreamDecoder.EarlyChange(parms) == 0 && PdfStreamDecoder.EarlyChange(null) == 1;
        });
}
