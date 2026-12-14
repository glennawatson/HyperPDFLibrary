// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent signature, permission, timestamp and byte-range conclusions of the public report.</summary>
public sealed class PdfSignatureValidationReportFuzzTests
{
    /// <summary>One good check cannot hide a failed check of a different kind.</summary>
    [Test]
    public void SummaryMatchesItsIndependentResults() =>
        Gen.Select(Gen.Byte, Gen.OneOf(PdfDigestMethod.Unknown, PdfDigestMethod.Sha256, PdfDigestMethod.Sha512)).Sample(static (flags, requested) =>
        {
            const int SignedFlag = 1;
            const int WholeFlag = 2;
            const int TimestampFlag = 4;
            const int PermittedFlag = 8;
            const int ChangedFlag = 16;
            const int KnownFlag = 32;
            var signed = (flags & SignedFlag) != 0;
            var whole = (flags & WholeFlag) != 0;
            var stamped = (flags & TimestampFlag) != 0;
            var permitted = (flags & PermittedFlag) != 0;
            var changed = (flags & ChangedFlag) != 0;
            var known = (flags & KnownFlag) != 0;
            var now = DateTimeOffset.UnixEpoch.AddDays(flags);
            var field = new PdfSignatureField(1, signed ? [flags] : [], [], string.Empty, string.Empty, now);
            var details = new PdfSignatureDetails(
                field,
                "approval",
                PdfSignatureFormat.CadesDetached,
                false,
                PdfMdpPermission.None,
                null,
                null,
                null,
                string.Empty,
                string.Empty,
                string.Empty,
                requested == PdfDigestMethod.Unknown ? null : new([requested], true),
                []);
            var stamp = stamped ? new PdfTimestampResult(now, signed, null, null) : null;
            var cms = PdfCmsResult.Failed(PdfCmsStatus.Malformed, "unavailable") with
            {
                DigestValid = whole, SignatureValid = signed, Signer = SignatureFixtures.Signer, SigningTime = now.AddDays(1),
                Timestamp = stamp, DigestAlgorithm = known ? CmsDigests.Sha256Oid : string.Empty,
            };
            PdfObjectChange[] changes = changed ? [new(0, PdfModificationKinds.Annotation, null, true), new(1, PdfModificationKinds.Pages, null, permitted)] : [];
            var report = new PdfSignatureValidationReport(details, new(PdfByteRangeStatus.Valid, flags, flags, 0, whole), changed, changes, cms);
            return report.ChangeKinds == (changed ? PdfModificationKinds.Annotation | PdfModificationKinds.Pages : PdfModificationKinds.None)
                && report.PermittedByMdp == (!changed || permitted) && report.CoversWholeDocument == whole
                && report.DigestMatchesSeedValue == (requested == PdfDigestMethod.Unknown || (known && requested == PdfDigestMethod.Sha256))
                && report.DigestValid == whole && report.SignatureValid == signed && report.Signature.IsSigned == signed
                && report.HasTimestamp == stamped && report.TimestampValid == (stamped && signed)
                && report.SignedAttributeTime == now.AddDays(1) && report.RecordedTime == now && ReferenceEquals(report.Signer, SignatureFixtures.Signer) && report.Chain is null;
        });
}
