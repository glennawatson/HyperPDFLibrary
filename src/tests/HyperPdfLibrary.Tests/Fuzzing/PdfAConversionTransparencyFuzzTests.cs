// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which page transparency settings can be removed without changing its drawing.</summary>
public sealed class PdfAConversionTransparencyFuzzTests
{
    /// <summary>A plain group may be removed for part one. A used transparency effect cannot be repaired by simply removing the group.</summary>
    [Test]
    public void TransparencyDependsOnTheDrawnEffectAndTarget() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("/BM [/Normal]", "/BM /Compatible", "/BM [/Multiply]", "/ca 0.5", "/SMask /None", "/SMask << >>")).Sample(static (modern, group, effect) =>
        {
            var entries = $"/Contents 4 0 R /Resources << /ExtGState << /G << {effect} >> >> >> {(group ? "/Group << /S /Transparency >>" : "/Group << /S /Other >>")}";
            var bytes = StructureDocuments.Build(string.Empty, entries, MiniPdf.Stream(string.Empty, "/G gs 0 0 1 1 re f"));
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, modern ? PdfALevel.PdfA2B : PdfALevel.PdfA1B, bytes, budget.Token);
            PdfAConversionTransparency.Apply(session);
            var transparent = effect is "/BM [/Multiply]" or "/ca 0.5" or "/SMask << >>";
            var page = PdfDocumentPages.GetPage(doc, 0);
            return session.HasProblems == (!modern && transparent) && page.Dictionary.ContainsKey(KnownName.Group) == (modern || !group)
                && (session.GetChanges().Length != 0) == (!modern && group && !transparent);
        });
}
