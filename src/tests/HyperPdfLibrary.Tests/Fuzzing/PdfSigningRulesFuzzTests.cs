// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent document and field restrictions on adding a signature.</summary>
public sealed class PdfSigningRulesFuzzTests
{
    /// <summary>Only signed fields impose restrictions; a lock, a no-changes certification and a second certification give independent reasons.</summary>
    [Test]
    public void EachSigningRestrictionHasItsOwnReason() =>
        Gen.Select(Gen.Byte, Gen.Enum<PdfMdpPermission>(), Gen.Enum<PdfMdpPermission>(), Gen.Enum<PdfMdpPermission>()).Sample(static (flags, certification, lockPermission, requested) =>
        {
            const int IsSigned = 1;
            const int Certifies = 2;
            const int Existing = 4;
            const int OwnLock = 8;
            const int Transform = 16;
            const int Match = 32;
            var signed = (flags & IsSigned) != 0;
            var certifies = (flags & Certifies) != 0;
            var existing = (flags & Existing) != 0;
            var locks = (flags & (OwnLock | Transform)) != 0;
            var matches = (flags & Match) != 0;
            var field = new PdfSigningField(default, new(null), "Approval.Second", default, null);
            var earlier = new PdfSignatureField(0, signed ? [flags] : [], [], string.Empty, string.Empty, null);
            var restriction = new PdfFieldLock(PdfFieldLockAction.Include, [matches ? "Approval" : "Other"], lockPermission);
            var detail = new PdfSignatureDetails(
                earlier,
                "First",
                PdfSignatureFormat.Pkcs7Detached,
                certifies,
                certification,
                (flags & Transform) != 0 ? restriction : null,
                (flags & OwnLock) != 0 ? restriction : null,
                null,
                string.Empty,
                string.Empty,
                string.Empty,
                null,
                []);
            var problems = new List<string>();
            PdfSigningRules.Check([], field, requested, problems);
            PdfSigningRules.Check([detail], existing ? field : null, requested, problems);
            var noChanges = (certifies && certification == PdfMdpPermission.NoChanges) || (locks && lockPermission == PdfMdpPermission.NoChanges);
            var expected = (noChanges ? 1 : 0) + (existing && locks && matches ? 1 : 0) + (requested != PdfMdpPermission.None ? 1 : 0);
            return problems.Count == (signed ? expected : 0) && PdfSigningRules.HasSignature([detail]) == signed && !PdfSigningRules.HasSignature([]);
        });

    /// <summary>Signing state distinguishes an empty value from a signature dictionary, independently of whether the field has its own lock.</summary>
    [Test]
    public void EmptyFieldsAndFieldLocksAreIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (existing, value, populated, locked) =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            if (value)
            {
                dictionary.Set(KnownName.V, populated ? PdfValue.FromDictionary(new(null)) : PdfValue.Null);
            }

            if (locked)
            {
                var settings = new PdfDictionary(null);
                settings.Set(names.Intern("Action"u8), PdfValue.FromName(names.Intern("All"u8)));
                dictionary.Set(KnownName.Lock, PdfValue.FromDictionary(settings));
            }

            var field = new PdfSigningField(default, dictionary, "Second", default, null);
            var rule = PdfSigningRules.FieldLockOf(existing ? field : null, names);
            return field.IsSigned == (populated && value) && (existing && locked ? rule?.Action == PdfFieldLockAction.All : rule is null);
        });
}
