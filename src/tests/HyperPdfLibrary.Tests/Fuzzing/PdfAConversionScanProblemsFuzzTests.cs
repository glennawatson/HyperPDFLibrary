// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a conservative inventory does not refuse a conversion solely because it saw an unused feature.</summary>
public sealed class PdfAConversionScanProblemsFuzzTests
{
    /// <summary>Only actual violations of the input give refusal notes. Marking more occurrences does not duplicate a note.</summary>
    [Test]
    public void ContentProblemsMatchTheInputNotTheCount() =>
        Gen.Select(Gen.Bool, Gen.Byte[1, byte.MaxValue], Gen.Bool).Sample(static (unknown, count, modern) =>
        {
            var bytes = StructureDocuments.Build(string.Empty, "/Contents 4 0 R", MiniPdf.Stream(string.Empty, unknown ? "UnknownOperator" : "q Q"));
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA1B, bytes, budget.Token);
            var facts = new PdfAConversionFacts
            {
                UndefinedOperators = count,
                UnreadableStreams = count,
                UnknownIntents = count,
                InlineForbiddenFilters = count,
                InlineInterpolated = count,
                MaxSaveDepth = FuzzInputs.MaximumTokens,
            };
            PdfAConversionScanProblems.Report(session, facts);
            var reportsUndefined = session.Applies(PdfARule.UndefinedOperator) && session.Breaks(PdfARule.UndefinedOperator);
            return Array.Exists(session.GetProblems(), static note => note.Description.Contains("commands", StringComparison.Ordinal)) == reportsUndefined && session.GetChanges().Length == 0;
        });
}
