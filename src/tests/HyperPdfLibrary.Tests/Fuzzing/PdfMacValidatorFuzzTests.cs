// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks integrity protection of every revision after an incremental metadata edit.</summary>
public sealed class PdfMacValidatorFuzzTests
{
    /// <summary>The original and updated revisions.</summary>
    private const int RevisionCount = 2;

    /// <summary>The number of metadata updates sampled.</summary>
    private const int Samples = 12;

    /// <summary>A fresh revision has its own valid token and leaves the original revision unchanged.</summary>
    /// <param name="cancellationToken">Cancels writing and verification.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task IncrementalUpdatesAuthenticateBothRevisions(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            async (revision, gcm, streamed) =>
            {
                var protection = MacProtection.Standard(gcm && AesGcm.IsSupported, MacProtection.MacRequired);
                var plainLayout = MacPdf.Create(protection, MacToken.Sha256, true);
                using var initial = StoreOpening.Open(plainLayout, AesGcmPdf.UserPassword);
                var original = streamed ? PdfCompactWriter.Save(initial, PdfCompactOptions.Default) : plainLayout;
                using var store = StoreOpening.Open(original, AesGcmPdf.UserPassword);
                var info = store.Trailer.GetDictionary(KnownName.Info)!.Clone();
                var subject = $"Review {revision:X2}";
                info.Set(KnownName.Subject, PdfValue.FromString(PdfText.Encode(subject)));
                StoreEditing.Replace(store, store.Trailer.GetRaw(KnownName.Info).AsReference(), PdfValue.FromDictionary(info));
                await using var output = new MemoryStream();
                var save = new PdfSaveReport();
                await PdfIncrementalWriter.SaveAsync(store, output, save, cancellationToken);
                var updated = output.ToArray();
                using var reopened = PdfDocumentReader.Open(updated, AesGcmPdf.UserPassword);
                var report = await PdfDocumentMac.GetIntegrityAsync(reopened, cancellationToken);
                await Assert.That(updated.AsSpan().StartsWith(original)).IsTrue();
                await Assert.That(save.PdfMacWritten).IsTrue();
                await Assert.That(PdfDocumentMetadata.GetInfo(reopened).Subject).IsEqualTo(subject);
                await Assert.That(report.Status).IsEqualTo(PdfMacStatus.Valid);
                await Assert.That(report.NeedsNotice && report.IsIntact).IsTrue();
                await Assert.That(report.Summary).IsNotEmpty();
                await Assert.That(report.Revisions.Count).IsEqualTo(RevisionCount);
                await Assert.That(report.Revisions.All(static entry => entry.Status == PdfMacStatus.Valid)).IsTrue();
            },
            iter: Samples);
}
