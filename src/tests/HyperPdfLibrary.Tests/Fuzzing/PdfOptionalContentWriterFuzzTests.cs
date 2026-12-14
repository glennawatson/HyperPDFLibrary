// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Adds a stamp's layer to documents with every shape of optional content.</summary>
public sealed class PdfOptionalContentWriterFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 2000;

    /// <summary>The optional content a document starts with.</summary>
    private static readonly string[] Catalogs =
    [
        string.Empty,
        "/OCProperties << >>",
        "/OCProperties << /OCGs [null 4 0 R 5 0 R] >>",
        "/OCProperties << /OCGs [5 0 R] /D << >> >>",
        "/OCProperties << /OCGs [5 0 R] /D << /Order [5 0 R] >> >>",
    ];

    /// <summary>The layer is listed once, however often it is asked for.</summary>
    [Test]
    public void EnsuringAGroupTwiceFindsIt() =>
        Gen.Select(Gen.Int[0, Catalogs.Length - 1], Gen.OneOf("Stamp", "Other", "日本語")).Sample(
            static (catalog, name) =>
            {
                using var document = StructureDocuments.Open(Catalogs[catalog], "7", "<< /Type /OCG /Name (Other) >>");
                using var transaction = PdfDocumentEditing.BeginEdit(document, "Stamp layer");
                var first = PdfOptionalContentWriter.EnsureGroup(document, transaction, name);
                var second = PdfOptionalContentWriter.EnsureGroup(document, transaction, name);
                return first.IsValid && first == second;
            },
            iter: Samples);
}
