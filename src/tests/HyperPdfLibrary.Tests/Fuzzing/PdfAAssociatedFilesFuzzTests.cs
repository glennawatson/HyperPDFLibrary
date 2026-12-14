// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the object identities collected from associated file arrays throughout a page and its resources.</summary>
public sealed class PdfAAssociatedFilesFuzzTests
{
    /// <summary>The object number of the first file specification after the generated graph.</summary>
    private const int FirstFile = 14;

    /// <summary>The number of distinct attachment sites in the graph.</summary>
    private const int Sites = 7;

    /// <summary>The attachment sites in the annotation graph.</summary>
    private const int Annotation = 2;

    /// <summary>The normal appearance form's site.</summary>
    private const int Appearance = 3;

    /// <summary>The rollover image's site.</summary>
    private const int Image = 4;

    /// <summary>The form reachable from a Type 3 font's resources.</summary>
    private const int FontForm = 5;

    /// <summary>Duplicate references, direct entries, resource cycles and invalid resource entries do not add unrelated files.</summary>
    [Test]
    public void GraphReachabilityDeterminesTheAssociatedFiles() =>
        Gen.Byte.Sample(static selections =>
        {
            var files = Enumerable.Range(FirstFile, Sites).ToArray();
            var entries = Array.ConvertAll(files, id => (selections & (1 << (id - FirstFile))) == 0
                ? "/AF [null << /Type /Filespec >>]"
                : string.Create(CultureInfo.InvariantCulture, $"/AF [null {id} 0 R {id} 0 R]"));
            var objects = new List<string>
            {
                $"<< /Type /StructElem /S /P {entries[1]} /K [0 4 0 R << /Type /MCR >> << /Type /OBJR >>] >>",
                $"<< /Subtype /Text {entries[Annotation]} /AP << /N 6 0 R /R << /On 7 0 R /Off null >> >> >>",
                MiniPdf.Stream($"/Subtype /Form {entries[Appearance]} /Resources 8 0 R", string.Empty),
                MiniPdf.Stream($"/Subtype /Image {entries[Image]}", string.Empty),
                "<< /XObject << /Form 6 0 R /bad false >> /Pattern << /Tile 9 0 R /Again 9 0 R /Shade 10 0 R /Alias 10 0 R /bad false >> /ExtGState << /a 11 0 R /b null /NoFont << >> >> >>",
                MiniPdf.Stream("/PatternType 1 /Resources 8 0 R", string.Empty),
                "<< /PatternType 2 /ExtGState 11 0 R >>",
                "<< /Font [12 0 R 1] >>",
                "<< /Subtype /Type3 /Resources << /XObject << /Last 13 0 R >> /Font << /Self 12 0 R /Other << /Subtype /TrueType >> /bad false >> >> >>",
                MiniPdf.Stream($"/Subtype /Form {entries[FontForm]}", string.Empty),
            };
            objects.AddRange(files.Select(static _ => "<< /Type /Filespec /F (a) >>"));
            using var document = StructureDocuments.OpenPage(
                $"/StructTreeRoot << /K 4 0 R >> {entries[0]}",
                $"/Annots [null 5 0 R << /Subtype /Text >>] /Resources 8 0 R {entries[^1]}",
                [.. objects]);
            using var budget = FuzzInputs.Budget();
            var found = PdfAAssociatedFiles.Collect(new(document, PdfALevel.PdfA3B, budget.Token));
            return found.SetEquals(files.Where(id => (selections & (1 << (id - FirstFile))) != 0));
        });
}
