// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that joined page streams, tiling patterns and graphics states share only the resources visible to them.</summary>
public sealed class PdfATextWalkFuzzTests
{
    /// <summary>A missing graphics state in either scope leaves the current font unchanged; a local state wins over a page state.</summary>
    [Test]
    public void ResourceLookupToleratesMissingScopesAndCategories() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(-1, 0, 1)), Gen.Const(shape.Pick(-1, 0, 1)))).Sample(static (local, page) =>
        {
            using var doc = StructureDocuments.Open("/P << /ExtGState << /F 1 >> >> /K << /ExtGState << /F 0 >> >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2B, budget.Token));
            state.PageResources = page switch { -1 => null, 0 => doc.Catalog, _ => doc.Catalog.GetDictionary(KnownName.P) };
            var own = local switch { -1 => null, 0 => doc.Catalog, _ => doc.Catalog.GetDictionary(KnownName.K) };
            var frame = new PdfATextFrame(own, default, -1);
            var value = PdfATextWalk.FindResource(state, frame, KnownName.ExtGState, KnownName.F);
            PdfATextWalk.ApplyGraphicsState(state, frame, value);
            var fallback = page == 1 ? 1 : -1;
            return frame.Graphics.Font is null && value.AsInteger(-1) == (local == 1 ? 0 : fallback);
        });

    /// <summary>Repeated resources are recorded once, and an unrecognised subtype is cached as an unusable font.</summary>
    [Test]
    public void UnknownFontAndRepeatedResourcesKeepTheirIdentities() =>
        Gen.OneOf(KnownName.Form, KnownName.Image, KnownName.Pattern).Sample(static subtype =>
        {
            using var doc = StructureDocuments.Open($"/Subtype /{subtype}");
            using var budget = FuzzInputs.Budget();
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2B, budget.Token));
            state.AddResources(doc.Catalog);
            state.AddResources(doc.Catalog);
            var value = PdfValue.FromDictionary(doc.Catalog);
            return PdfAFontLookup.FromValue(state, value) is null && PdfAFontLookup.FromValue(state, value) is null && state.Fonts.Count == 1
                && state.GetDistinctResources().SetEquals([doc.Catalog]);
        });

    /// <summary>A tiling pattern's own graphics state takes priority over the page's state. The state can select the font through its Font array.</summary>
    [Test]
    public void PatternAndPageTextSelectTheNearestFont() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("valid", "missing", "empty", "wrong")))).Sample(static (tiling, own, kind) =>
        {
            const string inherited = "/ExtGState << /G << /Font [7 0 R 1] >> >>";
            var selection = kind switch { "valid" => "[8 0 R 1]", "empty" => "[]", "wrong" => "[false]", _ => "null" };
            var local = own ? $"/Resources << /ExtGState << /G << /Font {selection} >> >> >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/StructParents 0 /Annots [false << >>] /Contents [4 0 R false 5 0 R] /Resources << {inherited} /Pattern << /Tiles 6 0 R >> >>",
                MiniPdf.Stream(string.Empty, "/G"),
                MiniPdf.Stream(string.Empty, "gs (A) Tj /Tiles scn"),
                MiniPdf.Stream($"/PatternType {(tiling ? 1 : 0)} {local}", "/G gs (B) Tj"),
                "<< /Subtype /Type1 /BaseFont /Helvetica >>",
                "<< /Subtype /TrueType /BaseFont /Private >>");
            using var budget = FuzzInputs.Budget();
            var walk = PdfATextWalk.Run(new(doc, PdfALevel.PdfA2B, budget.Token));
            var switched = tiling && own && kind == "valid";
            return walk.Used.Count == (switched ? 1 + 1 : 1) && walk.Used[0].Glyphs.ContainsKey('A') && walk.Used[0].Glyphs.ContainsKey('B') == (tiling && !switched)
                && (!switched || walk.Used[1].Glyphs.ContainsKey('B'));
        });

    /// <summary>An unavailable program is remembered as unreadable and never changes the enclosing text state.</summary>
    [Test]
    public void UnreadableStreamLeavesTheWalkAtItsEntryDepth() =>
        Gen.Byte.Sample(static value =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var stream = PdfAFontStreamsFuzzTests.ClosedStream(value);
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfATextWalk.WalkStream(state, stream, doc.Catalog, default);
            return state.Depth == 0 && state.Used.Count == 0 && state.Visited.Count == 1 && !state.Validation.Streams.TryGet(stream, budget.Token, out var data) && data.Length == 0;
        });
}
