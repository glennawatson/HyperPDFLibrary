// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that an edit raises the declared version only when the file does not already declare it.</summary>
public sealed class PdfCatalogVersionRaiseFuzzTests
{
    /// <summary>The highest minor version of PDF 1.</summary>
    private const int LastMinor = 7;

    /// <summary>The declared version becomes the newer of the header, the catalog and the version the edit needs.</summary>
    [Test]
    public void RaisesOnlyToANewerVersion() =>
        Gen.Select(Gen.Int[0, LastMinor], Gen.Int[0, LastMinor].Nullable(), Gen.Int[0, LastMinor]).Sample(static (header, catalog, needed) =>
        {
            var declared = catalog is { } minor ? $" /Version /1.{minor.ToString(CultureInfo.InvariantCulture)}" : string.Empty;
            var file = MiniPdf.Build($"<< /Type /Catalog /Pages 2 0 R{declared} >>", "<< /Type /Pages /Count 0 /Kids [] >>");
            Encoding.ASCII.GetBytes(header.ToString(CultureInfo.InvariantCulture)).CopyTo(file, "%PDF-1.".Length);
            using var document = PdfDocumentReader.Open(file, null);
            using var transaction = PdfDocumentEditing.BeginEdit(document, "Raise the version");
            var edits = new PdfObjectEdits(transaction, document.Objects);
            PdfCatalogEditor.RaiseVersion(edits, new(1, needed));
            edits.Flush();
            var current = Math.Max(header, catalog ?? header);
            var kept = catalog is { } declaredMinor ? $"1.{declaredMinor.ToString(CultureInfo.InvariantCulture)}" : null;
            var expected = needed > current ? $"1.{needed.ToString(CultureInfo.InvariantCulture)}" : kept;
            var name = document.Objects.Catalog.GetName(KnownName.Version);
            var written = name.IsNone ? null : Encoding.ASCII.GetString(document.Objects.Names.GetSpelling(name));
            var unset = new PdfVersion(0, needed).ToString() == (needed == 0 ? string.Empty : $"0.{needed.ToString(CultureInfo.InvariantCulture)}");
            return written == expected && unset && PdfVersionRules.Header(document.Objects) == new PdfVersion(1, header);
        });
}
