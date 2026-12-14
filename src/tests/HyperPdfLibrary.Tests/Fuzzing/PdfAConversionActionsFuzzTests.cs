// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the actions kept in a converted document, including action chains and additional triggers.</summary>
public sealed class PdfAConversionActionsFuzzTests
{
    /// <summary>A local destination is allowed at every level.</summary>
    private const string Local = "<< /S /GoTo >>";

    /// <summary>Launching a program is forbidden at every level.</summary>
    private const string Launch = "<< /S /Launch >>";

    /// <summary>The chain before conversion contains two actions and a non-action.</summary>
    private const int OriginalChainLength = 3;

    /// <summary>PDF/A-4 keeps an allowed trigger without replacing its containing dictionary.</summary>
    [Test]
    public void PermittedTriggersNeedNoRewrite() =>
        Gen.OneOf("GoTo", "URI", "GoToR").Sample(static action =>
        {
            using var doc = StructureDocuments.Open($"/AA << /E << /S /{action} >> >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA4, [], budget.Token);
            PdfAConversionActions.Apply(session);
            return session.GetChanges().Length == 0 && session.Store.Catalog.GetDictionary(KnownName.AA)!.ContainsKey(KnownName.E);
        });

    /// <summary>Actions are judged by type, level and owner, without removing navigation arrays or structure attributes.</summary>
    [Test]
    public void ActionTypesRespectTheTargetLevel() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.Bool, Gen.OneOf("NextPage", "PrevPage", "FirstPage", "LastPage", "Print")).Sample(
            static (level, widget, name) =>
            {
                string[] actions = ["GoTo", "GoToR", "Thread", "URI", "SubmitForm", "GoToE", "JavaScript", "RichMediaExecute", "GoToDp", "SetOCGState", "GoTo3DView", "Launch", "Named"];
                var entries = string.Join(' ', actions.Select(type => $"<< /Subtype /{(widget ? "Widget" : "Link")} /A << /S /{type} /N /{name} >> >>"));
                using var doc = StructureDocuments.Open($"/K [{entries}] /A << /O /Layout >> /OpenAction [3 0 R /Fit]");
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, level, [], budget.Token);
                PdfAConversionActions.Apply(session);
                var catalog = session.Store.Catalog;
                var kept = catalog.GetArray(KnownName.K)!;
                return catalog.GetDictionary(KnownName.A) is not null && catalog.GetArray(KnownName.OpenAction) is not null
                    && actions.Select((type, i) => kept.GetDictionary(i)!.ContainsKey(KnownName.A) == (!widget && Allowed(type, level, name))).All(static same => same);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Only forbidden links in a chain disappear, even when the dictionary also needs other changes.</summary>
    [Test]
    public void ChainsKeepTheOriginalOrder() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (array, forbidden, open) =>
        {
            var action = forbidden ? Launch : Local;
            var next = array ? $"[{Local} {action} true]" : action;
            using var doc = StructureDocuments.Open($"/S /GoTo /Next {next} /OpenAction {(open ? Launch : Local)}");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA1B, [], budget.Token);
            PdfAConversionActions.Apply(session);
            var catalog = session.Store.Catalog;
            var chain = catalog.GetArray(KnownName.Next);
            var follows = array
                ? chain is not null && chain.Count == OriginalChainLength - (forbidden ? 1 : 0) && chain.GetDictionary(0)!.IsName(KnownName.S, KnownName.GoTo) && chain.Get(chain.Count - 1).AsBoolean()
                : catalog.ContainsKey(KnownName.Next) != forbidden;
            PdfAConversionActions.Apply(session);
            return follows && catalog.ContainsKey(KnownName.OpenAction) != open && session.GetChanges().Length == (forbidden || open ? 1 : 0);
        });

    /// <summary>PDF/A-4 permits annotation triggers and gives form fields the wider trigger set. Earlier parts permit neither.</summary>
    [Test]
    public void AdditionalActionsRespectTheOwner() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.OneOf(string.Empty, "/T (field)", "/Kids []", "/T (field) /Kids []", "/FT /Btn", "/Subtype /Widget"), Gen.Bool, Gen.Bool)
            .Sample(
                static (level, owner, enter, extra) =>
                {
                    using var doc = StructureDocuments.Open($"{owner} /AA << /E {(enter ? Local : Launch)} /C {(extra ? Local : Launch)} >>");
                    using var budget = FuzzInputs.Budget();
                    var session = new PdfAConversionSession(doc, level, [], budget.Token);
                    PdfAConversionActions.Apply(session);
                    var kept = session.Store.Catalog.GetDictionary(KnownName.AA);
                    var form = owner is "/T (field) /Kids []" or "/FT /Btn" or "/Subtype /Widget";
                    var fourth = PdfALevels.Part(level) == PdfAClaim.Part4;
                    var hasEnter = fourth && enter;
                    var hasExtra = fourth && form && extra;
                    return (kept is null) == (!hasEnter && !hasExtra)
                        && (kept?.ContainsKey(KnownName.E) == true) == hasEnter && (kept?.ContainsKey(KnownName.C) == true) == hasExtra;
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Gets the permitted types for the requested edition.</summary>
    /// <param name="type">The action type.</param>
    /// <param name="level">The conformance level.</param>
    /// <param name="name">The named action.</param>
    /// <returns>Whether the action may stay.</returns>
    private static bool Allowed(string type, PdfALevel level, string name) => type switch
    {
        "GoTo" or "GoToR" or "Thread" or "URI" or "SubmitForm" => true,
        "GoToE" => PdfALevels.Part(level) != PdfAClaim.Part1,
        "JavaScript" or "RichMediaExecute" or "GoToDp" => PdfALevels.Part(level) == PdfAClaim.Part4,
        "SetOCGState" or "GoTo3DView" => level == PdfALevel.PdfA4E,
        "Named" => name != "Print",
        _ => false,
    };
}
