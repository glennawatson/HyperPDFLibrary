// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how stored signature entries are distinguished from ordinary dictionaries and read as constraints.</summary>
public sealed class PdfSignatureDictionariesFuzzTests
{
    /// <summary>The required digest-method flag in a seed dictionary.</summary>
    private const int DigestFlag = 0x40;

    /// <summary>The dictionary type identifying a document timestamp.</summary>
    private const string TimestampType = "DocTimeStamp";

    /// <summary>Recognition accepts either the signature type or the complete set of untyped signature keys.</summary>
    [Test]
    public void SignatureAndTimestampRecognitionAreIndependent() =>
        Gen.Select(Gen.OneOf(string.Empty, "Sig", TimestampType, "Page"), Gen.OneOf(string.Empty, "ETSI.RFC3161", "adbe.pkcs7.detached"), Gen.Byte).Sample(static (type, filter, flags) =>
        {
            var dictionary = new PdfDictionary(null);
            var names = new PdfNameTable();
            if (type.Length > 0)
            {
                dictionary.Set(KnownName.Type, PdfValue.FromName(names.Intern(type)));
            }

            if (filter.Length > 0)
            {
                dictionary.Set(KnownName.SubFilter, PdfValue.FromName(names.Intern(filter)));
            }

            KnownName[] keys = [KnownName.ByteRange, KnownName.Contents, KnownName.Filter];
            for (var i = 0; i < keys.Length; i++)
            {
                if ((flags & (1 << i)) != 0)
                {
                    dictionary.Set(keys[i], PdfValue.FromInteger(1));
                }
            }

            var untyped = (flags & ((1 << keys.Length) - 1)) == (1 << keys.Length) - 1;
            return PdfSignatureDictionaries.IsSignatureValue(dictionary, names) == (untyped || type is TimestampType or "Sig")
                && PdfSignatureDictionaries.IsDocumentTimestamp(dictionary, names) == (type == TimestampType || filter == "ETSI.RFC3161");
        });

    /// <summary>Seed lists preserve the file's order and unknown names. A lone name is read as a list of one.</summary>
    [Test]
    public void DigestConstraintsReadSingleAndArrayValues() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (flags, single) =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            if (PdfSignatureDictionaries.ReadSeedDigest(null, names) is not null || PdfSignatureDictionaries.ReadSeedDigest(dictionary, names) is not null)
            {
                return false;
            }

            var digest = PdfValue.FromName(names.Intern("SHA256"));
            dictionary.Set(KnownName.Ff, PdfValue.FromInteger(flags));
            dictionary.Set(names.Intern("DigestMethod"), single ? digest : PdfValue.FromArray(new(null, [digest, PdfValue.FromName(names.Intern("Unknown"))])));
            var seed = PdfSignatureDictionaries.ReadSeedDigest(dictionary, names)!;
            PdfDigestMethod[] expected = single ? [PdfDigestMethod.Sha256] : [PdfDigestMethod.Sha256, PdfDigestMethod.Unknown];
            return seed.IsRequired == ((flags & DigestFlag) != 0) && seed.Methods.SequenceEqual(expected);
        });

    /// <summary>A lock's permission is read only when present and in range.</summary>
    [Test]
    public void LockPermissionsMustBeInRange() =>
        Gen.Select(Gen.Bool, Gen.Int[(int)PdfMdpPermission.None - 1, (int)PdfMdpPermission.AnnotateFormFillAndSign + 1]).Sample(static (present, value) =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            if (present)
            {
                dictionary.Set(KnownName.P, PdfValue.FromInteger(value));
            }

            var expected = present && value >= (int)PdfMdpPermission.NoChanges && value <= (int)PdfMdpPermission.AnnotateFormFillAndSign ? (PdfMdpPermission)value : PdfMdpPermission.None;
            var read = PdfSignatureDictionaries.ReadLock(dictionary, names);
            return read is { Fields.Length: 0 } && read.Permission == expected && PdfSignatureDictionaries.ReadLock(null, names) is null;
        });

    /// <summary>Each reference contributes one digest in order, but only the first valid DocMDP permission is used.</summary>
    [Test]
    public void ReferencesRetainTheirOwnTransforms() =>
        Gen.Select(Gen.Byte, Gen.OneOf(string.Empty, "Include", "Exclude", "All", "Unknown")).Sample(static (number, action) =>
        {
            var names = new PdfNameTable();
            var references = new PdfArray(null);
            var parameters = new PdfDictionary(null);
            var field = $"Review{number}";
            parameters.Set(KnownName.Fields, PdfValue.FromArray(new(null, [PdfValue.FromString(Encoding.ASCII.GetBytes(field))])));
            if (action.Length != 0)
            {
                parameters.Set(names.Intern("Action"), PdfValue.FromName(names.Intern(action)));
            }

            var second = new PdfDictionary(null);
            second.Set(KnownName.P, PdfValue.FromInteger(1));
            references.Add(default);
            Add("DocMDP", parameters);
            Add("DocMDP", second);
            Add("FieldMDP", parameters);
            Add("UR3", parameters);
            Add(string.Empty, second);
            Add(field, second);
            var result = PdfSignatureDictionaries.ReadReferences(references, names);
            _ = Enum.TryParse<PdfFieldLockAction>(action, out var expectedAction);
            return result.DocMdp == PdfMdpPermission.FormFillAndSign && result.FieldMdp?.Action == expectedAction
                && result.FieldMdp.Fields.SequenceEqual([field]) && result.UsageRights is not null
                && result.DigestMethods.Length == references.Count && result.DigestMethods[0] == PdfDigestMethod.Unknown
                && result.DigestMethods.Skip(1).All(static d => d == PdfDigestMethod.Sha512);

            void Add(string method, PdfDictionary data)
            {
                var reference = new PdfDictionary(null);
                reference.Set(KnownName.TransformParams, PdfValue.FromDictionary(data));
                reference.Set(names.Intern("DigestMethod"), PdfValue.FromName(names.Intern("SHA512")));
                if (method.Length != 0)
                {
                    reference.Set(KnownName.TransformMethod, PdfValue.FromName(names.Intern(method)));
                }

                references.Add(PdfValue.FromDictionary(reference));
            }
        });
}
