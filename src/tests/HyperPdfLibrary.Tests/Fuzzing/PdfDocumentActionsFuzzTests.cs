// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks action chains, triggers and script names on documents with shared and missing entries.</summary>
public sealed class PdfDocumentActionsFuzzTests
{
    /// <summary>A shared child and a back edge are followed once; the next action may be an array, dictionary or invalid scalar.</summary>
    [Test]
    public void SharedActionsDoNotRepeatOrRecurseForever() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (key, loop) =>
        {
            const string root = "<< /S /Named /N /NextPage /Next [null 5 0 R 5 0 R 6 0 R] >>";
            using var doc = StructureDocuments.OpenPage(
                "/OpenAction 4 0 R /AA << /WP 4 0 R /DP 0 >> /Names << /JavaScript << /Names [(bad) 1 (empty) << >> (startup) 5 0 R] >> >>",
                "/AA << /O 5 0 R >>",
                root,
                $"<< /S /JavaScript /JS (print) /Next {(loop ? "4 0 R" : "0")} >>",
                "<< /S /Named /Next 7 0 R >>",
                "<< >>");
            var top = PdfDocumentActions.GetOpenAction(doc)!;
            var page = PdfDocumentPages.GetPage(doc, 0);
            var budget = (key & 1) + 1;
            var reduced = PdfDocumentActions.ReadActionNode(doc, top.Dictionary, [], 0, ref budget);
            var atDepth = (int)key;
            var stopped = PdfDocumentActions.ReadActionNode(doc, top.Dictionary, [], PdfLimits.MaxNesting, ref atDepth);
            return top.Next is [{ Subtype: "JavaScript", Next.Length: 0 }, { Next: [{ Subtype.Length: 0 }] }]
                && stopped.Next.Length == 0 && reduced.Next.Length == (key & 1)
                && PdfDocumentActions.GetTriggers(doc).Single().Event == "WP" && PdfDocumentActions.GetTriggers(doc, page).Single().Event == "O"
                && PdfDocumentActions.GetTriggers(doc, top.Dictionary).Length == 0 && PdfDocumentActions.GetDocumentScripts(doc) is [{ Name: "startup", Script: "print" }];
        });

    /// <summary>Explicit destinations synthesize GoTo actions; unknown destinations and missing open actions stay absent.</summary>
    [Test]
    public void OpenDestinationIsResolvedInThisDocument() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (valid, missing) =>
        {
            var entries = valid ? "/OpenAction [3 0 R /Fit]" : "/OpenAction /unbound";
            using var doc = StructureDocuments.Open(missing ? string.Empty : entries);
            return (PdfDocumentActions.GetOpenAction(doc)?.Action.Value is GoToAction) == (!missing && valid);
        });
}
