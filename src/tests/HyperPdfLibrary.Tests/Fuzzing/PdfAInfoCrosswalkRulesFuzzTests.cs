// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how Info dictionary values are compared with the corresponding XMP properties.</summary>
public sealed class PdfAInfoCrosswalkRulesFuzzTests
{
    /// <summary>A name-valued Info entry.</summary>
    private const string NameKind = "Name";

    /// <summary>An array-valued Info entry.</summary>
    private const string ArrayKind = "Array";

    /// <summary>An integer Info value.</summary>
    private const string Integer = "integer";

    /// <summary>A boolean Info value.</summary>
    private const string Boolean = "boolean";

    /// <summary>A real Info value.</summary>
    private const string Real = "real";

    /// <summary>The author field cannot represent a pair of creators.</summary>
    private const int AuthorPair = 2;

    /// <summary>An absent catalog packet cannot match a producer value. A missing producer needs no matching XMP property.</summary>
    [Test]
    public void MissingCatalogPacketIsComparedAsEmptyMetadata() =>
        Gen.Bool.Sample(static present =>
        {
            using var doc = StructureDocuments.Open(string.Empty, present ? "<< /Producer (writer) >>" : "<< >>");
            const int infoNumber = 4;
            doc.Objects.Trailer.Set(KnownName.Info, PdfValue.FromReference(new(infoNumber, 0)));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
            PdfAInfoCrosswalkRules.Check(context, null);
            return (context.FailureOf(PdfARule.InfoProducerMatchesXmp) is not null) == present;
        });

    /// <summary>A PDF number is compared as invariant text. In a PDF string only one final NUL is removed, after decoding its byte order mark.</summary>
    [Test]
    public void ProducerUsesTheDecodedValue() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("null", Integer, Real, Boolean, NameKind, ArrayKind, "utf8", "utf16", "string")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (kind, equal, nul) =>
        {
            var text = nul ? "Writer\0" : "Writer";
            var pdf = kind switch
            {
                Integer => "7",
                Real => "7.25",
                Boolean => "true",
                NameKind => "/Printer",
                ArrayKind => "[]",
                "utf8" => $"<EFBBBF{Convert.ToHexString(Encoding.UTF8.GetBytes(text))}>",
                "utf16" => $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))}>",
                "string" => nul ? "(Writer\\000)" : "(Writer)",
                _ => "null",
            };
            var matching = kind switch { Integer => "7", Real => "7.25", Boolean => "Boolean", NameKind or ArrayKind => kind, _ => "Writer" };
            using var doc = StructureDocuments.Open(string.Empty, $"<< /Producer {pdf} >>");
            const int info = 4;
            doc.Objects.Trailer.Set(KnownName.Info, PdfValue.FromReference(new(info, 0)));
            var property = new PdfAXmpNode(PdfAXmpNames.AdobePdf, "Producer", null, equal ? matching : "different");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
            PdfAInfoCrosswalkRules.Check(context, new(true, null, null, [property], null));
            return (context.FailureOf(PdfARule.InfoProducerMatchesXmp) is null) == (equal || kind == "null");
        });

    /// <summary>Both date entries must describe the same instant; a string author must match exactly one simple item.</summary>
    [Test]
    public void AuthorCardinalityAndDateInstantsAreIndependent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("2024-01-31T12:00:00+10:00", "2024-02-31T02:00:00Z", "invalid", "2024-01-31T12:00:00Z")),
            Gen.Const(shape.Pick(0, 1, AuthorPair)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (date, count, validPdf, match) =>
            {
                using var doc = StructureDocuments.Open(string.Empty, $"<< /Author (author) /ModDate ({(validPdf ? "D:20240131020000Z" : "bad")}) >>");
                const int info = 4;
                doc.Objects.Trailer.Set(KnownName.Info, PdfValue.FromReference(new(info, 0)));
                var creators = new PdfAXmpNode(PdfAXmpNames.DublinCore, "creator", null, string.Empty) { Form = PdfAXmpForm.Ordered };
                for (var index = 0; index < count; index++)
                {
                    creators.Children.Add(new(null, PdfAXmpNode.ItemName, null, match ? "author" : "other"));
                }

                var modification = new PdfAXmpNode(PdfAXmpNames.XmpBasic, "ModifyDate", null, date);
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
                PdfAInfoCrosswalkRules.Check(context, new(true, null, null, [creators, modification], null));
                return (context.FailureOf(PdfARule.InfoAuthorMatchesXmp) is null) == (count == 1 && match)
                    && (context.FailureOf(PdfARule.InfoModificationDateMatchesXmp) is null) == (validPdf && date == "2024-01-31T12:00:00+10:00");
            });
}
