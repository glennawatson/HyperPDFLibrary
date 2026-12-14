// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the permission bit in an encrypted document as read by a user, not its owner.</summary>
public sealed class AccessibilitySecurityScanFuzzTests
{
    /// <summary>Only PDF/UA-1 requires the extraction bit, irrespective of permission to copy ordinary content.</summary>
    [Test]
    public void ExtractionForAccessibilityDoesNotDependOnCopying() =>
        Gen.Select(Gen.Int, Gen.Bool, Gen.OneOf(0, PdfUaClaim.Part1, PdfUaClaim.Part2)).Sample(static (number, allow, part) =>
        {
            var password = number.ToString(CultureInfo.InvariantCulture);
            var permissions = allow ? PdfAccessPermissions.ExtractForAccessibility : PdfAccessPermissions.CopyContent;
            var options = new PdfEncryptionOptions { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = password, OwnerPassword = $"owner{password}", Permissions = permissions };
            using var source = StructureDocuments.Open(string.Empty);
            using var output = new MemoryStream();
            _ = PdfDocumentProtection.Protect(source, options, output);
            using var doc = PdfDocumentReader.Open(output.ToArray(), password);
            var pools = doc.Objects.ScratchPools;
            var findings = AccessibilityFindingCollection.Rent(pools);
            try
            {
                AccessibilitySecurityScan.Run(doc, part, findings);
                return findings.Counts[(int)PdfAccessibilityCode.SecurityBlocksAssistiveTechnology] == (part == PdfUaClaim.Part1 && !allow ? 1 : 0);
            }
            finally
            {
                AccessibilityFindingCollection.Release(pools, findings);
            }
        });
}
