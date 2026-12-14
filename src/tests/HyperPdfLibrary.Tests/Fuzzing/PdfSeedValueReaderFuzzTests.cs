// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that seed entries preserve array order and respect the entry limit, including inside a subject name.</summary>
public sealed class PdfSeedValueReaderFuzzTests
{
    /// <summary>The maximum entries accepted in one seed array or subject dictionary.</summary>
    private const int Limit = 256;

    /// <summary>Binary certificates, ASCII identifiers and PDF text strings are read using their respective encodings.</summary>
    [Test]
    public void CertificateArraysRespectTypesAndBounds() =>
        Gen.Select(Gen.OneOf(0, 1, Limit, Limit + 1), Gen.Bool, Gen.Bool, FuzzInputs.Bytes).Sample(static (count, withUrl, populated, der) =>
        {
            var names = new PdfNameTable();
            var cert = new PdfDictionary(null);
            var seed = new PdfDictionary(null);
            var values = new PdfArray(null);
            var policies = new PdfArray(null);
            var attributes = new PdfDictionary(null);
            const string Policy = "1.2.3.4";
            const string Usage = "1XXXXXXXX";
            for (var i = 0; i < count; i++)
            {
                values.Add(PdfValue.FromString(der));
                policies.Add(PdfValue.FromString("1.2.3.4"u8.ToArray()));
                attributes.Set(names.Intern($"Name{i}"), PdfValue.FromString(PdfText.Encode($"Å{i}")));
            }

            cert.Set(names.Intern("Subject"u8), PdfValue.FromArray(values));
            cert.Set(names.Intern("Issuer"u8), PdfValue.FromArray(values));
            cert.Set(names.Intern("SubjectDN"u8), PdfValue.FromArray(new(null, [default, PdfValue.FromDictionary(attributes)])));
            cert.Set(names.Intern("KeyUsage"u8), PdfValue.FromArray(new(null, [PdfValue.FromString("1XXXXXXXX"u8.ToArray())])));
            cert.Set(names.Intern("OID"u8), PdfValue.FromArray(policies));
            seed.Set(KnownName.Cert, PdfValue.FromDictionary(cert));
            var stamp = new PdfDictionary(null);
            var url = withUrl ? "https://tsa.example.test" : string.Empty;
            stamp.Set(names.Intern("URL"u8), PdfValue.FromString(Encoding.ASCII.GetBytes(url)));
            seed.Set(names.Intern("TimeStamp"u8), PdfValue.FromDictionary(stamp));
            if (populated)
            {
                var mdp = new PdfDictionary(null);
                mdp.Set(KnownName.P, PdfValue.FromInteger(count));
                seed.Set(names.Intern("MDP"u8), PdfValue.FromDictionary(mdp));
            }

            var parsed = PdfSeedValueReader.Read(seed, names)!;
            var certificate = parsed.Certificate!;
            var expected = Math.Min(count, Limit);
            return parsed.TimestampUrl == (withUrl ? url : null) && parsed.Mdp == (populated ? count : -1)
                && certificate.Subjects.Length == expected && certificate.Issuers.Length == expected && certificate.Policies.Length == expected
                && Array.TrueForAll(certificate.Subjects, bytes => bytes.AsSpan().SequenceEqual(der)) && Array.TrueForAll(certificate.Issuers, bytes => bytes.AsSpan().SequenceEqual(der))
                && Array.TrueForAll(certificate.Policies, static text => text == Policy) && certificate.KeyUsages.SequenceEqual([Usage]) && certificate.SubjectNames[0].Length == 0
                && certificate.SubjectNames[1].SequenceEqual(Enumerable.Range(0, expected).Select(static i => new PdfSeedNameAttribute($"Name{i}", $"Å{i}")));
        });
}
