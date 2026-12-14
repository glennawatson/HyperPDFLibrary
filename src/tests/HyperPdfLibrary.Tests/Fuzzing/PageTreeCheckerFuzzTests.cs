// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independent page-tree faults without requiring a page to open successfully.</summary>
public sealed class PageTreeCheckerFuzzTests
{
    /// <summary>The leaf object holding the generated boxes.</summary>
    private const int Leaf = 3;

    /// <summary>Structure diagnostics distinguish an incorrect parent generation from a missing or correct parent.</summary>
    [Test]
    public void FaultsDescribeTheDamagedEntries() =>
        Gen.Select(Gen.OneOf(string.Empty, "/Parent 2 0 R", "/Parent 2 1 R"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (parent, inherit, isPage, reversed) =>
        {
            var media = inherit ? "/MediaBox [0 0 20 20]" : string.Empty;
            var type = isPage ? "/Type /Page" : string.Empty;
            var bytes = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                $"<< /Kids [3 0 R 3 0 R null 1000 0 R << /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>] /Count 5 {media} >>",
                $"<< {type} {parent} /CropBox {(reversed ? "[10 0 0 10]" : "[0 0 10 10]")} >>");
            using var store = StoreOpening.Open(bytes, null);
            var faults = new List<PdfDiagnostic>();
            new PageTreeChecker(store, faults).Check();
            var leafFaults = faults.Where(static fault => fault.ObjectNumber == Leaf).ToArray();
            return Array.Exists(leafFaults, static f => f.Message.Contains("/Parent", StringComparison.Ordinal)) == (parent != "/Parent 2 0 R")
                && Array.Exists(leafFaults, static f => f.Message.Contains("/Type", StringComparison.Ordinal)) != isPage
                && Array.Exists(leafFaults, static f => f.Message.Contains("/MediaBox", StringComparison.Ordinal)) != inherit
                && Array.Exists(leafFaults, static f => f.Code == PdfDiagnosticCode.BadPageBox) == reversed
                && faults.Count(static f => f.Message.Contains("not a dictionary", StringComparison.Ordinal)) == 1 + 1;
        });

    /// <summary>Missing page trees and repeated descendant references terminate with a bounded list of faults.</summary>
    [Test]
    public void TraversalStopsAtMissingRootsAndDeepChildren() =>
        Gen.Bool.Sample(static missing =>
        {
            if (missing)
            {
                using var empty = StoreOpening.Open(MiniPdf.Build("<< /Type /Catalog >>"), null);
                var absent = new List<PdfDiagnostic>();
                new PageTreeChecker(empty, absent).Check();
                return absent.Count == 1 && absent[0].Message.Contains("no page tree", StringComparison.Ordinal);
            }

            var nodes = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>" };
            for (var depth = 0; depth <= PdfLimits.MaxPageTreeDepth; depth++)
            {
                var parent = depth + 1;
                nodes.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Parent {parent} 0 R /Kids [{parent + 1 + 1} 0 R] /Count 1 >>"));
            }

            nodes.Add("<< /Type /Page >>");
            using var deep = StoreOpening.Open(MiniPdf.Build([.. nodes]), null);
            var faults = new List<PdfDiagnostic>();
            new PageTreeChecker(deep, faults).Check();
            return faults.Count == PdfLimits.MaxPageTreeDepth + 1 && faults.TrueForAll(static fault => fault.Message.Contains("/Count", StringComparison.Ordinal));
        });
}
