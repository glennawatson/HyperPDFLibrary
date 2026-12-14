// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks identification and wrapper attributes independently of the XML parser.</summary>
public sealed class PdfAXmpPackageRulesFuzzTests
{
    /// <summary>No identification entries.</summary>
    private const string Missing = "missing";

    /// <summary>A different prefix or property.</summary>
    private const string Other = "other";

    /// <summary>Missing, structured and nonnumeric part values do not identify a part. A wrong prefix is a separate finding.</summary>
    [Test]
    public void IdentificationPartsAreSimpleNumbers() =>
        Gen.Select(Gen.OneOf(Missing, Other, "structured", "2", "x"), Gen.OneOf("A", "B", "U", "E", "F", "X"), Gen.Bool, Gen.OneOf(string.Empty, "bytes='4'", "encoding='UTF-8'"))
            .Sample(static (part, level, correctPrefix, header) =>
            {
                var name = correctPrefix ? "pdfaid" : Other;
                var value = new PdfAXmpNode(PdfAXmpNames.PdfAId, nameof(part), name, part) { Form = part == "structured" ? PdfAXmpForm.Struct : PdfAXmpForm.None };
                var conformance = new PdfAXmpNode(PdfAXmpNames.PdfAId, "conformance", name, level);
                PdfAXmpNode[] properties = part switch { Missing => [], Other => [conformance], _ => [value, conformance] };
                var packet = new PdfAXmpPacket(true, "UTF-8", header.Length == 0 ? null : header, properties, null);
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                PdfAXmpPackageRules.Check(context, new(packet, "catalog", true, [], []));
                PdfAXmpPackageRules.CheckIdentification(context, packet);
                return (context.FailureOf(PdfARule.IdentificationPart2) is null) == (part is Missing or "2")
                    && (context.FailureOf(PdfARule.IdentificationPartPrefix) is null) == (part is Missing or Other || correctPrefix)
                    && (context.FailureOf(PdfARule.XmpPacketBytes) is not null) == header.StartsWith("bytes", StringComparison.Ordinal)
                    && (context.FailureOf(PdfARule.XmpPacketEncoding) is not null) == header.StartsWith("encoding", StringComparison.Ordinal);
            });
}
