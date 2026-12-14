// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>A /Root that reaches the catalog through other references is saved as a file that opens without repair.</summary>
public sealed class CatalogPointerFuzzTests
{
    /// <summary>The most references between /Root and the catalog.</summary>
    private const int MaximumPointers = 4;

    /// <summary>The widest page generated.</summary>
    private const int MaximumWidth = 2000;

    /// <summary>The saved copy names the catalog dictionary itself, so reading it needs no repair and finds every page.</summary>
    [Test]
    public void CatalogBehindPointersIsSavedInItsPlace() =>
        Gen.Select(Gen.Int[1, MaximumPointers], Gen.Bool, Gen.Int[1, MaximumWidth], Gen.Bool).Sample(static (pointers, typed, width, linearized) =>
        {
            using var document = PdfDocumentReader.Open(Build(pointers, typed, width), null);
            var bytes = linearized ? PdfLinearizedWriter.Save(document) : PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default);
            using var saved = PdfDocumentReader.Open(bytes, null);
            return !saved.Objects.WasRepaired
                && saved.Objects.Catalog.IsName(KnownName.Type, KnownName.Catalog)
                && saved.PageCount == 1;
        });

    /// <summary>Builds a file whose /Root names an object that only points, directly or in turn, at the catalog.</summary>
    /// <param name="pointers">The number of objects that are only a reference.</param>
    /// <param name="typed">Whether the catalog states its type.</param>
    /// <param name="width">The page width.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int pointers, bool typed, int width)
    {
        // The page tree follows the pointers and the catalog after them.
        const int ObjectsBeforePages = 1;
        var pages = pointers + ObjectsBeforePages + 1;
        var objects = new List<string>();
        for (var number = 1; number <= pointers; number++)
        {
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        var type = typed ? "/Type /Catalog " : string.Empty;
        objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< {type}/Pages {pages} 0 R >>"));
        objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{pages + 1} 0 R] /Count 1 >>"));
        objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 {width} 792] >>"));
        return MiniPdf.Build([.. objects]);
    }
}
