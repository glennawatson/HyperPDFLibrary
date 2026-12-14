// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks action graphs including shared actions, outline links and additional actions.</summary>
public sealed class PdfAActionRulesFuzzTests
{
    /// <summary>An action directing the reader to a local destination.</summary>
    private const string LocalDestination = "GoTo";

    /// <summary>An action asking the reader to launch a file.</summary>
    private const string Launch = "Launch";

    /// <summary>A widget annotation.</summary>
    private const string WidgetOwner = "widget";

    /// <summary>A form field.</summary>
    private const string FieldOwner = "field";

    /// <summary>A shared action is checked once even if it is referenced from an outline cycle and several execution sites.</summary>
    [Test]
    public void ChainedActionsAreCheckedOnceAcrossOwners() =>
        Gen.Select(Gen.OneOf(LocalDestination, "GoToE", "JavaScript", "GoTo3DView", Launch), Gen.Bool, Gen.Bool).Sample(static (kind, named, direct) =>
        {
            using var doc = StructureDocuments.OpenPage(
                "/OpenAction 4 0 R /Outlines << /First 6 0 R >>",
                "/Annots [<< /Type /Annot /Subtype /Link /A 4 0 R >>]",
                $"<< /S /Named /N /{(named ? "NextPage" : "Unknown")} /Next {(direct ? "5 0 R" : "[true 5 0 R]")} >>",
                $"<< /S /{kind} /Next 4 0 R >>",
                "<< /First 7 0 R /Next 6 0 R >>",
                "<< /A 5 0 R >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4E, budget.Token);
            PdfAActionRules.Check(context);
            return (context.FailureOf(PdfARule.NamedAction)?.Count ?? 0) == (named ? 0 : 1)
                && (context.FailureOf(PdfARule.ActionTypePdfA1)?.Count ?? 0) == (kind == LocalDestination ? 0 : 1)
                && (context.FailureOf(PdfARule.ActionTypePdfA2)?.Count ?? 0) == (kind is LocalDestination or "GoToE" ? 0 : 1)
                && (context.FailureOf(PdfARule.ActionTypePdfA4)?.Count ?? 0) == (kind is "GoTo3DView" or Launch ? 1 : 0)
                && (context.FailureOf(PdfARule.ActionTypePdfA4E)?.Count ?? 0) == (kind == Launch ? 1 : 0);
        });

    /// <summary>Only page, catalog and non-widget annotation events are restricted. An action still needs a valid type on an unrestricted event.</summary>
    [Test]
    public void TriggerRulesDependOnTheOwner() =>
        Gen.Select(Gen.OneOf("page", "catalog", WidgetOwner, "link", FieldOwner), Gen.Bool, Gen.Bool).Sample(static (owner, allowed, action) =>
        {
            var aa = $"/AA << /{(allowed ? "Fo" : "Close")} {(action ? "<< /S /Launch >>" : "true")} >>";
            var catalog = owner == "catalog" ? aa : string.Empty;
            var page = owner == "page" ? aa : string.Empty;
            var field = owner == FieldOwner ? aa : string.Empty;
            var annotation = owner is WidgetOwner or "link" ? aa : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                $"{catalog} /AcroForm << /Fields [4 0 R] >>",
                $"{page} /Annots [5 0 R]",
                $"<< /T (field) /FT /Tx {field} >>",
                $"<< /Type /Annot /Subtype /{(owner == WidgetOwner ? "Widget" : "Link")} {annotation} >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
            PdfAActionRules.Check(context);
            return (context.FailureOf(PdfARule.AdditionalActionsTriggers) is not null) == (!allowed && owner is not (WidgetOwner or FieldOwner))
                && (context.FailureOf(PdfARule.ActionTypePdfA4) is not null) == action;
        });
}
