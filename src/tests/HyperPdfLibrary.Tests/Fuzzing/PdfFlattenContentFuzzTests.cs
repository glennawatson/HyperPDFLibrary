// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the operators and resources written for layered or tagged annotation drawings.</summary>
public sealed class PdfFlattenContentFuzzTests
{
    /// <summary>The reusable form object.</summary>
    private const int Form = 4;

    /// <summary>Shared forms, blend modes and indirect layers get one name; existing page resource names are not replaced.</summary>
    [Test]
    public void DrawingsKeepTheirOwnStateAndResourceNames() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (existing, namedTag, directLayer, overlay) =>
        {
            const string resources = "/Resources << /XObject << /HpFlat0 4 0 R >> /Properties << /HpFlatOc0 5 0 R >> /ExtGState << /HpFlatGs0 << >> >> >>";
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                existing ? resources : string.Empty,
                MiniPdf.Stream("/Subtype /Form /BBox [0 0 1 1]", "q Q"),
                "<< /Type /OCG /Name (Visible) >>");
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Place layered forms");
            using var budget = FuzzInputs.Budget();
            var session = new PdfFlattenSession(doc, edit, PdfFlattenOptions.Default, budget.Token);
            var page = PdfDocumentPages.GetPage(doc, 0);
            var copy = page.Dictionary.Clone();
            var layer = PdfValue.FromReference(new(Form + 1, 0));
            var form = new PdfFlattenForm(PdfValue.FromReference(new(Form, 0)), Matrix3x2.Identity);
            var tagged = new PdfFlattenMarking(PdfFlattenMarkingKind.Content, 1, namedTag ? KnownName.P : default(PdfName));
            var draw = new PdfFlattenDraw(form, overlay ? form : null, directLayer ? StoreReading.Resolve(doc.Objects, layer) : layer, tagged, doc.Objects.Names.Intern("Multiply"));
            PdfFlattenContent.Add(session, page, copy, [draw, draw with { Marking = PdfFlattenMarking.Artifact }, new(form, null, default, PdfFlattenMarking.None, default)]);
            edit.Replace(page.Id, PdfValue.FromDictionary(copy));
            edit.Commit();
            var content = FlattenTestDocuments.Content(doc, 0);
            var written = copy.GetDictionary(KnownName.Resources)!;
            var start = existing ? 1 : 0;
            var expectedDraws = overlay ? Form + 1 : Form - 1;
            return written.GetDictionary(KnownName.XObject)!.Count == start + 1 && written.GetDictionary(KnownName.ExtGState)!.Count == start + 1
                && written.GetDictionary(KnownName.Properties)!.Count == start + 1 + (directLayer ? 1 : 0)
                && content.Contains(namedTag ? "/P <<" : "/Span <<", StringComparison.Ordinal) && content.Contains("/Artifact BMC", StringComparison.Ordinal)
                && content.Split(" Do").Length - 1 == expectedDraws;
        });
}
