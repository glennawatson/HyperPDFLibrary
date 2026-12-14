// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks removal counts and the entries that remain on unsigned signature fields.</summary>
public sealed class PdfDocumentSignatureEditingFuzzTests
{
    /// <summary>Only a filled signature and the optional permission dictionary are removed; removal is idempotent.</summary>
    [Test]
    public void UnsignedCopyKeepsItsField() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (filled, permissions) =>
        {
            using var document = StructureDocuments.Open(
                $"/AcroForm << /Fields [4 0 R] >> {(permissions ? "/Perms << >>" : string.Empty)}",
                $"<< /FT /Sig /T (sign here) {(filled ? "/V 5 0 R" : string.Empty)} >>",
                "<< /Type /Sig /Contents <00> /ByteRange [0 1 2 1] >>");
            var removed = PdfDocumentSignatureEditing.RemoveSignatures(document);
            var field = document.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!.GetDictionary(0)!;
            return removed == (filled ? 1 : 0) + (permissions ? 1 : 0) && field.GetText(KnownName.T) == "sign here" && !field.ContainsKey(KnownName.V)
                && !document.Catalog.ContainsKey(KnownName.Perms) && PdfDocumentSignatureEditing.RemoveSignatures(document) == 0;
        });
}
