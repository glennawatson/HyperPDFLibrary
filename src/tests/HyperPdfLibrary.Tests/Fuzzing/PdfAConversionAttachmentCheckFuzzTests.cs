// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both the PDF/A part and the actual validity of an embedded file.</summary>
public sealed class PdfAConversionAttachmentCheckFuzzTests
{
    /// <summary>A conforming attachment from part 1 or 2 is always accepted. Part 4 requires a part 4 parent. A mere claim is not enough.</summary>
    [Test]
    public void AttachmentMustPassItsOwnClaimedLevel() =>
        Gen.Select(Gen.OneOf(PdfALevel.PdfA1B, PdfALevel.PdfA2B, PdfALevel.PdfA3B, PdfALevel.PdfA4), Gen.Bool, Gen.OneOf("valid", "invalid", "plain")).Sample(static (level, later, kind) =>
        {
            using var doc = StructureDocuments.Open("/K 4 0 R", "<< /Type /Filespec /EF << >> /F (inside.pdf) >>");
            using var budget = FuzzInputs.Budget();
            using var input = StructureDocuments.Open(string.Empty);
            using var output = new MemoryStream();
            var result = PdfAConverter.SaveAsPdfA(input, level, output, budget.Token);
            var bytes = kind switch
            {
                "valid" => output.ToArray(),
                "invalid" => ConversionTestPdf.ClaimedHelveticaText(PdfALevels.Part(level), PdfALevels.Conformance(level)),
                _ => StructureDocuments.Build(string.Empty, string.Empty),
            };
            const int specification = 4;
            var file = StructureDocuments.Dictionary(doc, specification);
            file.GetDictionary(KnownName.EF)!.Set(KnownName.F, PdfValue.FromStream(new(new(doc.Objects), bytes)));
            var session = new PdfAConversionSession(doc, later ? PdfALevel.PdfA4 : PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionAttachmentCheck.RequirePdfA(session, PdfAConversionAttachmentList.Find(session));
            var allowed = level is PdfALevel.PdfA1B or PdfALevel.PdfA2B || (later && level == PdfALevel.PdfA4);
            return result.Converted && session.HasProblems != (kind == "valid" && allowed);
        });
}
