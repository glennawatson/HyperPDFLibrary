// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks changes made to a catalog when converting it to different PDF/A levels.</summary>
public sealed class PdfAConversionCatalogFuzzTests
{
    /// <summary>Catalog cleanup preserves unrelated name trees and allows document JavaScript only in part four.</summary>
    [Test]
    public void RemovingProhibitedEntriesPreservesOtherNames() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (modern, names, extras) =>
        {
            var trees = names ? "/Names << /Dests << >> /JavaScript << >> /AlternatePresentations << >> >>" : string.Empty;
            using var doc = StructureDocuments.Open($"{trees} {(extras ? "/Perms << >> /Requirements [] /NeedsRendering true" : string.Empty)}");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA1B, [], budget.Token);
            PdfAConversionCatalog.Apply(session);
            var count = session.GetChanges().Length;
            PdfAConversionCatalog.Apply(session);
            var catalog = session.Store.Catalog;
            var named = catalog.GetDictionary(KnownName.Names);
            return !session.HasProblems && session.GetChanges().Length == count && !catalog.Has("Requirements") && !catalog.ContainsKey(KnownName.NeedsRendering)
                && !catalog.ContainsKey(KnownName.Perms) && (named?.Has("Dests") == true) == names && (named?.ContainsKey(KnownName.JavaScript) == true) == (names && modern)
                && named?.Has("AlternatePresentations") != true;
        });

    /// <summary>Level A cannot invent a missing structure tree. With a tree it sets Marked and preserves existing MarkInfo entries.</summary>
    [Test]
    public void MarkingNeedsAnExistingTree() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (tree, info, marked) =>
        {
            var extra = info ? $"/MarkInfo << /Other true /Marked {(marked ? "true" : "false")} >>" : string.Empty;
            using var doc = StructureDocuments.Open($"{extra} {(tree ? "/StructTreeRoot << >>" : string.Empty)}");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2A, [], budget.Token);
            PdfAConversionCatalog.Apply(session);
            PdfAConversionCatalog.Apply(session);
            var result = session.Store.Catalog.GetDictionary(KnownName.MarkInfo);
            return session.HasProblems != tree && (result?.Get(result.Key("Marked")).AsBoolean() == true) == (tree || (info && marked))
                && (result?.Has("Other") == true) == info && session.GetChanges().Length == (tree && !(info && marked) ? 1 : 0);
        });
}
