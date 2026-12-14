// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a font program is only cut down when every font using it can be accounted for.</summary>
public sealed class FontSubsetPlannerFuzzTests
{
    /// <summary>The number of generated documents to plan.</summary>
    private const int Samples = 800;

    /// <summary>The object number of the font.</summary>
    private const int FontNumber = 5;

    /// <summary>One roll in this many, plus one, takes an awkward choice.</summary>
    private const int Rarely = 5;

    /// <summary>The number of independent awkward choices.</summary>
    private const int Choices = 9;

    /// <summary>Divides a length in two, or claims twice the pages.</summary>
    private const int Halves = 2;

    /// <summary>The kinds of font generated.</summary>
    private enum Kind
    {
        /// <summary>A simple TrueType font.</summary>
        Simple = 0,

        /// <summary>A composite font with two-byte codes.</summary>
        Composite = 1,

        /// <summary>A composite font whose codes are three bytes long.</summary>
        WideCodes = 2,

        /// <summary>A composite font with Compact Font Format outlines.</summary>
        Compact = 3,
    }

    /// <summary>The fonts a plan may be limited to.</summary>
    private enum Limit
    {
        /// <summary>No limit.</summary>
        None = 0,

        /// <summary>Limited to the document's font.</summary>
        ThisFont = 1,

        /// <summary>Limited to a font that is not there.</summary>
        AnotherFont = 2,
    }

    /// <summary>A program is only subset when a page shows its font and nothing else needs it whole.</summary>
    [Test]
    public void OnlyAccountedProgramsAreSubset()
    {
        var awkward = Gen.Int[0, Rarely].Select(static roll => roll == 0).Array[Choices];
        Gen.Select(Gen.Enum<Kind>(), Gen.Enum<Limit>(), awkward).Sample(
            static (kind, limit, choices) =>
            {
                var variant = new Variant(kind, choices[0], choices[1], choices[2], choices[3], choices[4], choices[5], choices[6], choices[7]) { NoDescendant = choices[Choices - 1] };
                var file = Build(variant);
                using var document = PdfDocumentReader.Open(file, null);
                using var unreadable = PdfDocumentReader.OpenWith(Unreadable(), PdfOpenOptions.Default with { Recovery = false });
                var resources = new OptimizerResources();
                var scanner = ContentUsageScanner.Rent(document, CancellationToken.None);
                scanner.ScanDocument(null, CancellationToken.None);
                var graph = OptimizerGraph.Collect(document.Objects, false, null, resources);
                using var state = FontPlanState.Rent(resources);
                state.LimitToOnlyFonts = limit != Limit.None;
                _ = state.OnlyFonts.Add(limit == Limit.ThisFont ? FontNumber : 0);
                FontSubsetPlanner.Plan(variant.PagesUnreadable ? unreadable : document, scanner, graph, state, new(), CancellationToken.None);
                var sound = state.Subsets.Count == 0 || (!variant.InForm && limit != Limit.AnotherFont && !variant.PagesUnreadable);
                graph.Return();
                scanner.Return();
                return sound;
            },
            iter: Samples);
    }

    /// <summary>Builds a document whose page content cannot be read without recovery.</summary>
    /// <returns>The file.</returns>
    private static byte[] Unreadable() => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >>",
        "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>",
        "<< /Length 100000 >>\nstream\n0 g\nendstream");

    /// <summary>Builds a document with one embedded font.</summary>
    /// <param name="variant">How the font and page are made.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Variant variant)
    {
        const string CMap = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap 1 begincodespacerange <000000> <FFFFFF> "
            + "endcodespacerange 1 begincidrange <000000> <FFFFFF> 0 endcidrange endcmap end end";
        var form = variant.InForm ? "/AcroForm << /Fields [] /DR << /Font << /F1 5 0 R >> >> >>" : string.Empty;
        var descriptor = Descriptor(variant);
        var described = variant.InlineDescriptor ? descriptor : "6 0 R";
        var subtype = variant.Kind == Kind.Compact ? "CIDFontType0" : "CIDFontType2";
        var cid = $"<< /Type /Font /Subtype /{subtype} /BaseFont /PVLTestSans /CIDToGIDMap /Identity /FontDescriptor {described} >>";
        var program = Encoding.Latin1.GetString(TestFont.Create());
        var data = variant.BrokenProgram ? program[..(program.Length / Halves)] : program;
        var compact = Encoding.Latin1.GetString(TestCffFont.ExtractProgram(TestCffFont.Create(new() { CidKeyed = true })));
        var descendant = variant.InlineDescendant ? cid : "9 0 R";
        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {form} >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            MiniPdf.Stream(string.Empty, Content(variant)),
            Font(variant, described, Descendants(variant, descendant)),
            descriptor,
            MiniPdf.Stream(string.Create(CultureInfo.InvariantCulture, $"/Length1 {data.Length}"), data),
            "<< /NotAStream true >>",
            cid,
            MiniPdf.Stream("/Type /CMap /CMapName /Wide /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>", CMap),
            MiniPdf.Stream("/Subtype /CIDFontType0C", compact));
    }

    /// <summary>Writes the font descriptor.</summary>
    /// <param name="variant">How the font is made.</param>
    /// <returns>The dictionary.</returns>
    private static string Descriptor(Variant variant)
    {
        var name = variant.Unnamed ? string.Empty : "/FontName /PVLTestSans";
        var (key, stream) = variant.Kind == Kind.Compact ? new ProgramEntry("FontFile3", "11 0 R") : new ProgramEntry("FontFile2", "7 0 R");
        return $"<< /Type /FontDescriptor {name} /Flags 32 /FontBBox [0 -200 1000 800] /Ascent 800 /Descent -200 /{key} {(variant.NoProgram ? "8 0 R" : stream)} >>";
    }

    /// <summary>Writes a composite font's descendant entry: present, empty or missing.</summary>
    /// <param name="variant">How the font is made.</param>
    /// <param name="descendant">The descendant font, or a reference to it.</param>
    /// <returns>The entry.</returns>
    private static string Descendants(Variant variant, string descendant)
    {
        if (!variant.NoDescendant)
        {
            return $"/DescendantFonts [{descendant}]";
        }

        return variant.InlineDescendant ? string.Empty : "/DescendantFonts []";
    }

    /// <summary>Writes the font dictionary.</summary>
    /// <param name="variant">How the font is made.</param>
    /// <param name="descriptor">The descriptor, or a reference to it.</param>
    /// <param name="descendants">A composite font's descendant entry.</param>
    /// <returns>The dictionary.</returns>
    private static string Font(Variant variant, string descriptor, string descendants) => variant.Kind == Kind.Simple
        ? $"<< /Type /Font /Subtype /TrueType /BaseFont /PVLTestSans /Encoding /WinAnsiEncoding /FontDescriptor {descriptor} >>"
        : $"<< /Type /Font /Subtype /Type0 /BaseFont /PVLTestSans /Encoding {(variant.Kind == Kind.WideCodes ? "10 0 R" : "/Identity-H")} {descendants} >>";

    /// <summary>Writes the page content, with codes that have no text and codes beyond the usual range.</summary>
    /// <param name="variant">How the page is made.</param>
    /// <returns>The content.</returns>
    private static string Content(Variant variant)
    {
        var shown = variant.Kind switch
        {
            Kind.Simple => "(Hello \\201\\000)",
            Kind.WideCodes => "<000029200000000045>",
            _ => "<002900450000>",
        };
        return variant.Unshown ? "0 g" : $"BT /F1 24 Tf 10 50 Td {shown} Tj ET";
    }

    /// <summary>How one generated document is made.</summary>
    /// <param name="Kind">The kind of font.</param>
    /// <param name="InlineDescriptor">Whether the descriptor is written in place.</param>
    /// <param name="InlineDescendant">Whether the descendant font is written in place.</param>
    /// <param name="Unnamed">Whether the descriptor has no font name.</param>
    /// <param name="InForm">Whether the form's default resources use the font.</param>
    /// <param name="Unshown">Whether no page shows text in the font.</param>
    /// <param name="NoProgram">Whether the program reference leads to something that is not a stream.</param>
    /// <param name="BrokenProgram">Whether the program is cut short.</param>
    /// <param name="PagesUnreadable">Whether the pages cannot be read to the end.</param>
    private sealed record Variant(
        Kind Kind,
        bool InlineDescriptor,
        bool InlineDescendant,
        bool Unnamed,
        bool InForm,
        bool Unshown,
        bool NoProgram,
        bool BrokenProgram,
        bool PagesUnreadable)
    {
        /// <summary>Gets a value indicating whether a composite font lists no descendant.</summary>
        internal bool NoDescendant { get; init; }
    }

    /// <summary>Where a descriptor keeps its program.</summary>
    /// <param name="Key">The descriptor key.</param>
    /// <param name="Stream">The reference to the program.</param>
    private sealed record ProgramEntry(string Key, string Stream);
}
