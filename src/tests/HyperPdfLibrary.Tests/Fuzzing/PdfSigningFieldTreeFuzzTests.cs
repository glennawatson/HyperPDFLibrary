// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Walks generated form field trees for signature fields and free names.</summary>
public sealed class PdfSigningFieldTreeFuzzTests
{
    /// <summary>The number of generated forms.</summary>
    private const int Samples = 1500;

    /// <summary>The most entries in one field list.</summary>
    private const int MostEntries = 3;

    /// <summary>The depth of generated kids.</summary>
    private const int Depth = 2;

    /// <summary>The prefix of document timestamp fields.</summary>
    private const string Timestamp = "DocTimeStamp";

    /// <summary>The page tree of the generated files.</summary>
    private const string PageTree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";

    /// <summary>The partial names fields are given.</summary>
    private static readonly string[] Names = ["a", "Signature1", "Signature2", "DocTimeStamp1", "Signature3"];

    /// <summary>A free name is never one the form uses, and every signature field found has a page or none.</summary>
    [Test]
    public void GeneratedFormsAreWalked()
    {
        var fields = Field(Depth).Array[0, MostEntries].Select(static entries => string.Join(' ', entries));
        var form = Gen.OneOf(Gen.Const(string.Empty), fields.Select(static list => $"/AcroForm << /Fields [{list}] >>"), Gen.Const("/AcroForm << >>"));
        var annotations = Gen.OneOf(Gen.Const(string.Empty), Gen.Const("/Annots [7 0 R 4 0 R]"), Gen.Const("/Annots [1.5]"));
        Gen.Select(form, annotations).Sample(Walks, iter: Samples);
    }

    /// <summary>A field with no widget is on no page.</summary>
    [Test]
    public void AFieldWithoutAWidgetIsOnNoPage() =>
        Gen.Select(Gen.String, Gen.Int).Sample(static (name, seen) =>
        {
            using var document = PdfDocumentReader.Open(MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", PageTree, $"<< /Type /Page /Parent 2 0 R /Seen {seen} >>"), null);
            var field = new PdfSigningField(default, new(null), name, default, null);
            return PdfSigningFields.PageOf(document, field) == -1;
        });

    /// <summary>Generates one entry of a field list.</summary>
    /// <param name="depth">The levels of kids still allowed.</param>
    /// <returns>The entry in PDF syntax.</returns>
    private static Gen<string> Field(int depth)
    {
        var name = Gen.OneOf(Gen.Const(string.Empty), Gen.Int[0, Names.Length - 1].Select(static index => $"/T ({Names[index]})"));
        var type = Gen.OneOf(Gen.Const(string.Empty), Gen.Const("/FT /Sig"), Gen.Const("/FT /Tx"), Gen.Const("/FT /Sig /V << >>"));
        var page = Gen.OneOf(Gen.Const(string.Empty), Gen.Const("/P 3 0 R"), Gen.Const("/P 9 0 R"));
        var kids = depth == 0
            ? Gen.Const(string.Empty)
            : Gen.OneOf(
                Gen.Const(string.Empty),
                Field(depth - 1).Array[0, MostEntries].Select(static entries => $"/Kids [{string.Join(' ', entries)}]"));
        var dictionary = Gen.Select(name, type, page, kids, static (partial, kind, on, below) => $"<< {partial} {kind} {on} {below} >>");
        return Gen.Frequency((Names.Length, dictionary), (1, Gen.Const("4 0 R")), (1, Gen.Const("1.5")));
    }

    /// <summary>Walks one form.</summary>
    /// <param name="form">The catalog entry.</param>
    /// <param name="annotations">The page's annotation entry.</param>
    /// <returns><see langword="true"/> when names and pages are consistent.</returns>
    private static bool Walks(string form, string annotations)
    {
        var file = MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {form} >>",
            PageTree,
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] {annotations} >>",
            "<< /FT /Sig /T (Signature4) /Subtype /Widget >>");
        using var document = PdfDocumentReader.Open(file, null);
        var store = document.Objects;
        var next = PdfSigningFields.NextName(store);
        var stamp = PdfSigningFields.NextName(store, Timestamp);
        var free = !PdfSigningFields.IsUsed(store, next) && !PdfSigningFields.IsUsed(store, stamp) && PdfSigningFields.Find(store, next) is null;
        foreach (var name in Names.Concat(["Signature4", "a.a", string.Empty]))
        {
            if (PdfSigningFields.Find(store, name) is not { } field)
            {
                continue;
            }

            free &= field.Name == name && PdfSigningFields.PageOf(document, field) is -1 or 0;
        }

        return free;
    }
}
