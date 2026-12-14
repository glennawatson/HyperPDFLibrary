// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the entry bound on a large document security store.</summary>
public sealed class PdfSecurityStoreReaderFuzzTests
{
    /// <summary>The entry limit for one VRI dictionary or stream array.</summary>
    private const int Limit = 4096;

    /// <summary>The number of full-sized dictionaries to inspect.</summary>
    private const int Samples = 4;

    /// <summary>A VRI's timestamp stream is optional and separate from the document's certificate and revocation streams.</summary>
    [Test]
    public void VriStreamsRemainAssociatedWithTheirEntry() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (data, stamped, revocation) =>
        {
            var names = new PdfNameTable();
            var catalog = new PdfDictionary(null);
            var dss = new PdfDictionary(null);
            var vri = new PdfDictionary(null);
            var entry = new PdfDictionary(null);
            var stream = PdfValue.FromStream(new(new(null), data));
            var values = PdfValue.FromArray(new(null, [default, stream]));
            catalog.Set(KnownName.DSS, PdfValue.FromDictionary(dss));
            dss.Set(KnownName.VRI, PdfValue.FromDictionary(vri));
            dss.Set(names.Intern("Certs"u8), values);
            vri.Set(names.Intern("ab"u8), PdfValue.FromDictionary(entry));
            entry.Set(KnownName.Cert, values);
            if (stamped)
            {
                entry.Set(names.Intern("TS"u8), stream);
            }

            if (revocation)
            {
                entry.Set(names.Intern("OCSP"u8), values);
                dss.Set(names.Intern("CRLs"u8), values);
            }

            var output = PdfSecurityStoreReader.Read(catalog, names);
            var info = output.Vri["AB"];
            return info.Key == "AB" && info.Certificates.Single().AsSpan().SequenceEqual(data) && output.Certificates.Single().AsSpan().SequenceEqual(data)
                && (stamped ? info.Timestamp is not null && info.Timestamp.AsSpan().SequenceEqual(data) : info.Timestamp is null)
                && output.HasRevocationData == revocation && info.OcspResponses.Length == (revocation ? 1 : 0) && info.Crls.Length == 0;
        });

    /// <summary>The last allowed VRI key is read, but the next distinct key is not.</summary>
    [Test]
    public void VriStopsAtTheEntryLimit() =>
        Gen.Byte.Sample(Check, iter: Samples);

    /// <summary>Builds a dictionary of distinct VRI names with two entries that straddle its limit.</summary>
    /// <param name="suffix">The varying suffix on the names.</param>
    /// <returns>Whether the outer valid entry was ignored and the inner one was read.</returns>
    private static bool Check(byte suffix)
    {
        var names = new PdfNameTable();
        var catalog = new PdfDictionary(null);
        var dss = new PdfDictionary(null);
        var vri = new PdfDictionary(null, Limit + 1);
        catalog.Set(KnownName.DSS, PdfValue.FromDictionary(dss));
        dss.Set(KnownName.VRI, PdfValue.FromDictionary(vri));
        for (var i = 1; i < Limit; i++)
        {
            vri.Add(names.Intern($"F{i:X}-{suffix:X}"), PdfValue.FromInteger(i));
        }

        var entry = PdfValue.FromDictionary(new(null));
        vri.Add(names.Intern("inside"), entry);
        vri.Add(names.Intern("outside"), entry);
        var result = PdfSecurityStoreReader.Read(catalog, names);
        return result.Vri.Count == 1 && result.Vri.ContainsKey("INSIDE");
    }
}
