// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between unconditional resource refusals, confirmed violations and actual changes.</summary>
public sealed class PdfAConversionResourceTallyFuzzTests
{
    /// <summary>Unused resource candidates do not stop conversion of a file that passes their checks. An invalid halftone cannot be retained.</summary>
    [Test]
    public void ResourceReportsDistinguishFixesFromRefusals() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (changed, halftone, candidates) =>
        {
            var input = StructureDocuments.Build(string.Empty, string.Empty);
            using var doc = PdfDocumentReader.Open(input, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, input, budget.Token);
            var hits = candidates ? 1 : 0;
            var tally = new PdfAConversionResourceTally { PostScript = hits, UnknownBlendModes = hits, BadBitDepths = hits, BadHalftones = halftone ? 1 : 0 };
            tally.Report(session, changed ? 1 : 0);
            return session.GetChanges().Length == (changed ? 1 : 0)
                && Array.Exists(session.GetProblems(), static note => note.Description.Contains("halftone", StringComparison.Ordinal)) == halftone;
        });
}
