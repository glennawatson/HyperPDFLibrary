// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks structure destinations and the names and activation of optional-content configurations.</summary>
public sealed class WtpdfNavigationScanFuzzTests
{
    /// <summary>A destination pointing to the page dictionary.</summary>
    private const string Page = "[3 0 R /Fit]";

    /// <summary>SD takes precedence on a local GoTo action; only an explicit destination to a page needs reporting.</summary>
    [Test]
    public void DestinationPrecedencePreservesStructureLinks() =>
        Gen.Select(Gen.OneOf(Page, "[]", "(named)", "[0 /Fit]", "[<< /Type /StructElem >>]"), Gen.OneOf("GoTo", "URI", string.Empty), Gen.Bool, Gen.Bool)
            .Sample(static (destination, action, structure, direct) =>
            {
                var target = direct ? Page : "null";
                var entry = action.Length == 0 ? string.Empty : $"/A << /S /{action} /D {destination} {(structure ? "/SD []" : string.Empty)} >>";
                using var document = StructureDocuments.OpenPage(string.Empty, $"/Annots [null << /Subtype /Link /Dest {target} {entry} >>]");
                using var budget = FuzzInputs.Budget();
                List<PdfWtpdfFinding> findings = [];
                WtpdfNavigationScan.Run(document, findings, budget.Token);
                return findings.Exists(static f => f.Clause == "8.8") == (action == "GoTo" ? !structure && destination == Page : direct);
            });

    /// <summary>Extra configurations require a name on all configurations. Automatic state is never allowed.</summary>
    [Test]
    public void OptionalContentFindingsCountEveryConfiguration() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("null", "[]", "[false << /Name (layer) >>]"), Gen.Bool).Sample(static (defaults, named, configs, automatic) =>
        {
            var entries = $"/Name {(named ? "(default)" : "()")} /AS {(automatic ? "[]" : "null")}";
            var properties = $"/OCProperties << /D {(defaults ? $"<< {entries} >>" : "null")} /Configs {configs} >>";
            using var document = StructureDocuments.Open(properties);
            using var budget = FuzzInputs.Budget();
            List<PdfWtpdfFinding> findings = [];
            WtpdfNavigationScan.Run(document, findings, budget.Token);
            var missingName = defaults && !named && configs.Contains("layer", StringComparison.Ordinal);
            return findings.Count == (missingName ? 1 : 0) + (defaults && automatic ? 1 : 0)
                && findings.TrueForAll(static finding => finding.Clause == "8.7" && finding.Profile == PdfWtpdfProfile.Accessibility);
        });
}
