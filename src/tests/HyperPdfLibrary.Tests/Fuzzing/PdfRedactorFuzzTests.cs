// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.PageObjects;
using HyperPdfLibrary.Tests.Redaction;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a compact redacted file no longer contains the marked text and keeps the other lines.</summary>
public sealed class PdfRedactorFuzzTests
{
    /// <summary>The number of documents saved with each generated set of options.</summary>
    private const int Samples = 32;

    /// <summary>The two areas of a split mark.</summary>
    private const int SplitAreas = 2;

    /// <summary>After redaction, the page must not refer to a thumbnail that still shows its old content.</summary>
    [Test]
    public void ApplyingDiscardsThePreviousThumbnail() =>
        Gen.Byte.Sample(
            static extent =>
            {
                using var document = StructureDocuments.OpenPage(string.Empty, "/Thumb 4 0 R", "<< /Length 0 >>\nstream\n\nendstream");
                RedactionSamples.Mark(document, new PdfRectangle(0, 0, extent, extent));
                var report = PdfRedactor.Apply(document, PdfRedactionOptions.Default);
                var page = PdfPageAnnotations.GetPageDictionary(document.Objects, PdfDocumentPages.GetPage(document, 0));
                return report.Regions == 1 && !page.ContainsKey(document.Objects.Names.Intern("Thumb"u8));
            },
            iter: Samples);

    /// <summary>Removing a line and saving it works with either save API, even when two marks share the page.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task SavingRemovesOnlyMarkedText() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            static async (suffix, split, prune, paint, asynchronous) =>
            {
                using var budget = FuzzInputs.Budget();
                var secret = string.Create(CultureInfo.InvariantCulture, $"Private{suffix}");
                var bytes = PageObjectSamples.Page(RedactionSamples.ThreeLines.Replace(RedactionSamples.HiddenWord, secret, StringComparison.Ordinal));
                using var document = PdfDocumentReader.Open(bytes, null);
                var options = PdfRedactionOptions.Default with { RemoveUnusedResources = prune, PruneToUnicode = prune, ScrubMetadata = !prune, DrawOverlay = paint };
                await Assert.That(PdfRedactor.Apply(document, options).IsEmpty).IsTrue();
                if (split)
                {
                    RedactionSamples.Mark(document, RedactionSamples.PrefixArea);
                    RedactionSamples.Mark(document, RedactionSamples.AlphaArea);
                }
                else
                {
                    RedactionSamples.Mark(document, RedactionSamples.SecretLine);
                }

                await using var output = new MemoryStream();
                var report = asynchronous
                    ? await PdfRedactor.ApplyAndSaveAsync(document, output, options, budget.Token)
                    : PdfRedactor.ApplyAndSave(document, output, options);
                await Assert.That(report).IsEqualTo(new(1, split ? SplitAreas : 1, secret.Length, 0, 0, 0, 0, 0, 0, 0));
                var saved = output.ToArray();
                await Assert.That(RedactionSamples.Contains(saved, secret)).IsFalse();
                await Assert.That(RedactionSamples.TextOf(saved)).Contains(RedactionSamples.Public);
                await Assert.That(PdfRedactor.Apply(document, options, budget.Token)).IsEqualTo(PdfRedactionReport.Empty);
            },
            iter: Samples);
}
