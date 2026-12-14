// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks FDF file specifications, revision identifiers and field tree bounds without serialising a PDF.</summary>
public sealed class FdfDictionaryReaderFuzzTests
{
    /// <summary>Repeated references yield one field. Text streams and PDF names are decoded without confusing their representations.</summary>
    [Test]
    public void RepeatedFieldsHaveOneValue() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (number, richStream) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { NextNumberState = 1 };
            var field = new PdfDictionary(store);
            var text = $"Choice{number}";
            var bytes = PdfText.Encode(text);
            field.Set(KnownName.T, PdfValue.FromString("Field"u8.ToArray()));
            field.Set(KnownName.V, PdfValue.FromName(store.Names.Intern(text)));
            field.Set(store.Names.Intern("RV"), richStream ? PdfValue.FromStream(new(new(store), bytes)) : PdfValue.FromString(bytes));
            var entry = PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromDictionary(field)));
            var scripts = new PdfDictionary(store);
            scripts.Set(store.Names.Intern("Before"), PdfValue.FromStream(new(new(store), bytes)));
            var fdf = new PdfDictionary(store);
            fdf.Set(KnownName.JavaScript, PdfValue.FromDictionary(scripts));
            fdf.Set(KnownName.Fields, PdfValue.FromArray(new(store, [entry, entry, default])));
            fdf.Set(KnownName.Encoding, PdfValue.FromName(store.Names.Intern("UTF_8")));
            var result = new PdfInterchangeData();
            FdfDictionaryReader.Read(fdf, result);
            var found = result.Fields.Single();
            return found.Name == "Field" && found.ValueIsName && found.Value == text && found.RichText == text
                && result.Encoding == "UTF_8" && result.JavaScript is { After: null, AfterPermsReady: null } script && script.Before == text;
        });

    /// <summary>The Unicode filename is preferred and the modified ID is optional.</summary>
    [Test]
    public void FileNamesAndIdentifiersKeepTheirOwnEncodings() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, unicode, modified) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var data = new PdfInterchangeData();
            var fdf = new PdfDictionary(store);
            var spec = new PdfDictionary(store);
            spec.Set(KnownName.F, PdfValue.FromString("abc.pdf"u8.ToArray()));
            if (unicode)
            {
                spec.Set(store.Names.Intern("UF"), PdfValue.FromString(PdfText.Encode("猫.pdf")));
            }

            var ids = new PdfArray(store, [PdfValue.FromString(bytes)]);
            if (modified)
            {
                ids.Add(PdfValue.FromString([.. bytes, 0]));
            }

            fdf.Set(KnownName.ID, PdfValue.FromArray(ids));
            fdf.Set(KnownName.F, PdfValue.FromDictionary(spec));
            fdf.Set(KnownName.Differences, PdfValue.FromStream(new(new(store), bytes)));
            FdfDictionaryReader.Read(fdf, data);
            return data.FileHref == (unicode ? "猫.pdf" : "abc.pdf") && data.OriginalId == Convert.ToHexString(bytes)
                && data.ModifiedId == (modified ? $"{Convert.ToHexString(bytes)}00" : null) && data.Differences.Span.SequenceEqual(bytes);
        });

    /// <summary>At the maximum depth a field can still change flags without a value; an extra level is rejected.</summary>
    [Test]
    public void FieldWalkBoundsBothDirectAndUnnamedParents() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (flags, tooDeep) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var field = new PdfDictionary(store);
            var name = $"Field{flags}";
            field.Set(KnownName.T, PdfValue.FromString(Encoding.ASCII.GetBytes(name)));
            field.Set(KnownName.Ff, PdfValue.FromInteger(flags));
            var levels = PdfLimits.MaxNesting + (tooDeep ? 1 : 0);
            for (var i = 1; i < levels; i++)
            {
                var parent = new PdfDictionary(store);
                parent.Set(KnownName.Kids, PdfValue.FromArray(new(store, [PdfValue.FromDictionary(field)])));
                field = parent;
            }

            var fdf = new PdfDictionary(store);
            fdf.Set(KnownName.Fields, PdfValue.FromArray(new(store, [PdfValue.FromDictionary(field)])));
            var data = new PdfInterchangeData();
            try
            {
                FdfDictionaryReader.Read(fdf, data);
                var result = data.Fields.Single();
                return !tooDeep && result.Name == name && result.Flags == flags && result.Value is null;
            }
            catch (PdfException ex)
            {
                return tooDeep && ex.Error == PdfError.Format;
            }
        });
}
