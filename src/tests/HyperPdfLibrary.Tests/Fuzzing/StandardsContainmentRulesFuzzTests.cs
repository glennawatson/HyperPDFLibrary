// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the parent-child rules as written in Table 5 and Annex L and as applied to grouped tags.</summary>
public sealed class StandardsContainmentRulesFuzzTests
{
    /// <summary>The standard table tag name.</summary>
    private const string Table = "Table";

    /// <summary>Both profile wordings name the same pair. Content items and artifacts are not element pairs.</summary>
    [Test]
    public void RuleSyntaxPreservesThePair() =>
        Gen.Select(Gen.OneOf("P", Table, "Artifact", "marked content"), Gen.OneOf("Caption", "TD", "Artifact", "content item"), Gen.Bool, Gen.Bool)
            .Sample(static (parent, child, once, conditional) =>
            {
                var qualifier = conditional ? ", as a grouping element," : string.Empty;
                var table = $"<{parent}>{qualifier} {(once ? "shall contain at most one" : "shall not contain")} <{child}>";
                var annex = $"{parent} elem {(once ? "should contain zero or one" : "should not contain")} {child} kid";
                var valid = parent is "P" or Table && child is "Caption" or "TD";
                var kind = once ? StandardsContainmentKind.AtMostOnce : StandardsContainmentKind.Forbidden;
                return StandardsContainmentRules.TryParse(table, out var tableRule) == valid && StandardsContainmentRules.TryParse(annex, out var annexRule) == valid
                    && (!valid || (tableRule == new StandardsContainmentRule(kind, parent, child, conditional) && annexRule == tableRule with { Conditional = false }));
            });

    /// <summary>Table 5 sees the immediate parent. Annex L sees through a Part or Div and enforces the grandparent's rule.</summary>
    [Test]
    public void GroupingChangesTheParentOnlyUnderAnnexL() =>
        Gen.Select(Gen.OneOf("Part", "Div"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (group, annex, nested, known) =>
        {
            const string root = "/StructTreeRoot << /K 4 0 R >>";
            using var document = StructureDocuments.Open(
                root,
                $"<< /Type /StructElem /S /{(known ? "Quote" : "PrivateTag")} /K [0 {(nested ? "5 0 R" : "6 0 R")}] >>",
                $"<< /Type /StructElem /S /{group} /P 4 0 R /K 6 0 R >>",
                "<< /Type /StructElem /S /Table >>");
            var flags = new bool[StandardsRulePlans.PairCount];
            using var budget = FuzzInputs.Budget();
            StandardsContainmentRules.Collect(PdfStructureTree.Load(document), flags, annex, budget.Token);
            return StandardsRulePlans.TryGetPairId(new(StandardsContainmentKind.Forbidden, "Quote", Table), out var index) && flags[index] == (known && (!nested || annex));
        });

    /// <summary>Only a repeated table header violates the at-most-one rule, regardless of other children.</summary>
    [Test]
    public void CountedChildrenRemainDistinct() =>
        Gen.Select(Gen.Bool, Gen.OneOf("TBody", "TFoot", "TD", "PrivateTag")).Sample(static (repeated, other) =>
        {
            using var document = StructureDocuments.Open(
                "/StructTreeRoot << /K 4 0 R >>",
                "<< /Type /StructElem /S /Table /K [5 0 R 6 0 R] >>",
                "<< /Type /StructElem /S /THead >>",
                $"<< /Type /StructElem /S /{(repeated ? "THead" : other)} >>");
            using var budget = FuzzInputs.Budget();
            var flags = new bool[StandardsRulePlans.PairCount];
            StandardsContainmentRules.Collect(PdfStructureTree.Load(document), flags, false, budget.Token);
            return StandardsRulePlans.TryGetPairId(new(StandardsContainmentKind.AtMostOnce, Table, "THead"), out var index) && flags[index] == repeated;
        });
}
