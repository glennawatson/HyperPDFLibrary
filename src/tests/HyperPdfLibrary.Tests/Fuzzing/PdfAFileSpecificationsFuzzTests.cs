// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how file specifications found through a name tree combine with those marked by object type.</summary>
public sealed class PdfAFileSpecificationsFuzzTests
{
    /// <summary>Direct entries in a name tree have no object number. Repeated references to typed and untyped specifications are each counted once.</summary>
    [Test]
    public void EmbeddedFileTreeFindsUntypedSpecifications() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (cycle, count) =>
        {
            const int typed = 5;
            const int untyped = 6;
            string[] extra = [$"<< /Kids [null 7 0 R {(cycle ? "4 0 R" : string.Empty)}] >>", "<< /Type /Filespec >>", "<< >>",
                "<< /Names [(a) 5 0 R (b) 6 0 R (c) 6 0 R (d) << /F (direct) >> (e) null] >>", .. Enumerable.Repeat("null", count)];
            using var doc = StructureDocuments.Open("/Names << /EmbeddedFiles 4 0 R >>", extra);
            using var budget = FuzzInputs.Budget();
            var found = PdfAFileSpecifications.Collect(new(doc, PdfALevel.PdfA3B, budget.Token));
            return found.Select(static item => item.Number).Order().SequenceEqual([-1, typed, untyped]);
        });
}
