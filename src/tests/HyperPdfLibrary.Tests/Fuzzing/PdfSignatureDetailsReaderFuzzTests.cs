// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field identity and retained snapshots across revisions.</summary>
public sealed class PdfSignatureDetailsReaderFuzzTests
{
    /// <summary>Changing the range, the contents, or the object's generation makes a different identity.</summary>
    [Test]
    public void MatchesTheEntireReferenceAndSignedRange() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (offset, indirect, oldGeneration) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var value = new PdfDictionary(store);
            value.Set(KnownName.Contents, PdfValue.FromString([offset]));
            value.Set(KnownName.ByteRange, PdfValue.FromArray(new(store, [PdfValue.FromInteger(offset)])));
            var raw = PdfValue.FromDictionary(value);
            var id = StoreEditing.Add(store, raw);
            var field = new PdfDictionary(store);
            field.Set(KnownName.FT, PdfValue.FromName(KnownName.Sig));
            field.Set(KnownName.V, indirect ? PdfValue.FromReference(id) : raw);
            var form = new PdfDictionary(store);
            form.Set(KnownName.Fields, PdfValue.FromArray(new(store, [PdfValue.Null, PdfValue.FromDictionary(field)])));
            store.Catalog.Set(KnownName.AcroForm, PdfValue.FromDictionary(form));
            var perms = new PdfDictionary(store);
            var cert = oldGeneration ? PdfValue.FromReference(new(id.Number, id.Generation + 1)) : field.GetRaw(KnownName.V);
            perms.Set(KnownName.DocMDP, cert);
            store.Catalog.Set(KnownName.Perms, PdfValue.FromDictionary(perms));
            var fields = new List<PdfSignatureDetails>();
            PdfSignatureDetailsReader.Read(store, fields);
            var saved = fields.Single();
            PdfSignatureDetailsReader.Read(store, fields, [saved]);
            var retained = fields.Count == 0;
            PdfSignatureDetails[] alternatives =
            [
                saved with { Field = saved.Field with { Contents = [] } },
                saved with { Field = saved.Field with { ByteRange = [] } },
                saved with { Field = saved.Field with { ByteRange = [offset + 1] } },
                saved with { Field = saved.Field with { Contents = [(byte)(offset ^ 1)] } },
            ];
            PdfSignatureDetailsReader.Read(store, fields, alternatives);
            return saved.IsCertification == !oldGeneration && retained && fields.Single().Field.Contents.AsSpan().SequenceEqual(saved.Field.Contents);
        });

    /// <summary>All public signature formats have distinct PDF subfilters. Unknown names are not aliases.</summary>
    [Test]
    public void RecognizesExactSubfilterNames() =>
        Gen.OneOf("adbe.pkcs7.detached", "ETSI.CAdES.detached", "adbe.pkcs7.sha1", "ETSI.RFC3161", "adbe.x509.rsa_sha1").Sample(static name =>
        {
            var expected = name switch
            {
                "adbe.pkcs7.detached" => PdfSignatureFormat.Pkcs7Detached,
                "ETSI.CAdES.detached" => PdfSignatureFormat.CadesDetached,
                "adbe.pkcs7.sha1" => PdfSignatureFormat.Pkcs7Sha1,
                "ETSI.RFC3161" => PdfSignatureFormat.Rfc3161,
                _ => PdfSignatureFormat.X509RsaSha1,
            };
            return PdfSignatureDetailsReader.FormatOf(name) == expected && PdfSignatureDetailsReader.FormatOf($"{name}.") == PdfSignatureFormat.Unknown;
        });
}
