// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Requirements;
using HyperPdfLibrary.Tests.Requirements;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the limits for reading versions, handlers and requirement lists.</summary>
public sealed class PdfRequirementReaderFuzzTests
{
    /// <summary>The number of documents generated for each boundary case.</summary>
    private const int Samples = 16;

    /// <summary>A non-name version has no version text and cannot be read as a whole-number version.</summary>
    [Test]
    public void ScalarVersionsMustBeNames() =>
        Gen.OneOf("true", "0", "[1]", "(1.7)").Sample(static entry =>
        {
            using var doc = RequirementDocuments.Open($"[<< /S /Navigation /V {entry} >>]");
            return PdfDocumentRequirements.GetRequirements(doc).Requirements is [var requirement] && requirement.Version is { Text.Length: 0, IsValid: false, IsExtension: false };
        });

    /// <summary>A missing trailing version component compares as zero, even when the other side has extra components.</summary>
    [Test]
    public void VersionComponentsCompareNumerically() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (major, patch) =>
        {
            var version = major.ToString(CultureInfo.InvariantCulture);
            var longer = string.Create(CultureInfo.InvariantCulture, $"{version}.0.{patch}");
            var malformed = $"{version}.bad";
            return Math.Sign(PdfRequirementReader.CompareVersions(version, longer)) == -Math.Sign(patch)
                && Math.Sign(PdfRequirementReader.CompareVersions(longer, version)) == Math.Sign(patch)
                && PdfRequirementReader.CompareVersions(version, malformed) == 0;
        });

    /// <summary>Script names stop at the text limit. Handler arrays retain well-formed entries up to the count limit, including vendor handlers.</summary>
    [Test]
    public void HandlerLimitsApplyToRetainedEntriesAndText() =>
        Gen.Int[0, PdfLimits.MaxRequirementText].Sample(
            static extra =>
            {
                var script = new string('a', PdfLimits.MaxRequirementText + extra);
                var handlers = string.Concat(Enumerable.Repeat("null << /S /Other >> ", PdfLimits.MaxRequirementHandlers + 1));
                using var document = RequirementDocuments.Open(
                    $"[<< /S /Navigation /RH << /S /JS /Script ({script}) >> >> << /S /Navigation /RH [{handlers}] >> << /S /Navigation /RH [null <<>>] >>]");
                var requirements = PdfDocumentRequirements.GetRequirements(document).Requirements;
                return requirements[0].Handlers.Single().ScriptName == script[..PdfLimits.MaxRequirementText]
                    && requirements[1].Handlers.Count == PdfLimits.MaxRequirementHandlers
                    && requirements[^1].Handlers.Count == 0;
            },
            iter: Samples);

    /// <summary>Arrays beyond the limit retain exactly the bounded prefix, while malformed and absent arrays remain distinguishable.</summary>
    [Test]
    public void ListLimitsPreserveTheReasonForAnEmptyResult() =>
        Gen.Int[0, Samples].Sample(
            static extra =>
            {
                using var document = RequirementDocuments.Open(RequirementDocuments.Repeated(PdfLimits.MaxRequirements + extra));
                using var invalid = RequirementDocuments.Open("false");
                using var absent = RequirementDocuments.Open("null");
                var read = PdfDocumentRequirements.GetRequirements(document);
                var skipped = PdfDocumentRequirements.GetRequirements(invalid);
                var empty = PdfDocumentRequirements.GetRequirements(absent);
                return read.Requirements.Count == PdfLimits.MaxRequirements && read.WasTruncated == (extra != 0)
                    && !skipped.IsEmpty && skipped.SkippedEntries == 1 && empty.IsEmpty
                    && ReferenceEquals(PdfDocumentRequirements.Evaluate(invalid), PdfRequirementAssessment.Empty)
                    && !(empty with { WasTruncated = true }).IsEmpty;
            },
            iter: Samples);

    /// <summary>Malformed versions are ignored but named extensions and higher numeric versions are not implicitly supported.</summary>
    [Test]
    public void VersionsDistinguishUnreadableAndUnsupported() =>
        Gen.Byte.Sample(
            static digit =>
            {
                var longName = new string('1', PdfLimits.MaxRequirementText + 1);
                var name = string.Create(CultureInfo.InvariantCulture, $"2.0.{digit}");
                const int emptyExtension = 2;
                using var document = RequirementDocuments.Open(
                    $"[<< /S /Navigation /V /{longName} >> << /S /Navigation /V << /Vendor 1 >> >> << /S /Navigation /V << >> >> << /S /Navigation /V /{name} >>]");
                var results = PdfDocumentRequirements.Evaluate(document).Results;
                return results[0].IsMet && results[0].Requirement.Version is { IsValid: false }
                    && results[1].Outcome == PdfRequirementOutcome.VersionNotSupported
                    && results[1].Requirement.Version is { IsExtension: true, Text: "Vendor" }
                    && results[emptyExtension].Requirement.Version is { IsExtension: true, IsValid: false, Text.Length: 0 }
                    && results[^1].IsMet == (digit == 0);
            },
            iter: Samples);
}
