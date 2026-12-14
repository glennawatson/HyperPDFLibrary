// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Inserts a page from a file with a generated outline into files with every shape of outline.</summary>
public sealed class PdfCarryOutlinesFuzzTests
{
    /// <summary>The number of generated pairs of files.</summary>
    private const int Samples = 20_000;

    /// <summary>The number of outline entries in the source.</summary>
    private const int Entries = 7;

    /// <summary>The number of entries at the top level.</summary>
    private const int Top = 3;

    /// <summary>The object number of the first entry.</summary>
    private const int FirstEntry = 8;

    /// <summary>The destinations an entry may have: none, the copied page, the other page and junk.</summary>
    private static readonly string[] Destinations = [string.Empty, "/Dest [3 0 R /Fit]", "/Dest [4 0 R /Fit]", "/Dest (nowhere)"];

    /// <summary>The actions an entry may have.</summary>
    private static readonly string[] Actions =
    [
        string.Empty, "/A << /S /GoTo /D [3 0 R /Fit] >>", "/A << /S /GoTo /D [4 0 R /Fit] >>", "/A << /S /URI /URI (u) >>", "/A 7", "/A << /D [3 0 R /Fit] >>",
    ];

    /// <summary>The structure elements an entry may name: none, the copied one and one that stays behind.</summary>
    private static readonly string[] Elements = [string.Empty, "/SE 6 0 R", "/SE 7 0 R"];

    /// <summary>The outlines a target may have.</summary>
    private static readonly string[] Targets =
    [
        string.Empty,
        "/Outlines 4 0 R",
        "/Outlines << >>",
        "/Outlines 5 0 R",
        "/Outlines 6 0 R",
        "/Outlines 7 0 R",
        "/Outlines 10 0 R",
        "/Outlines 5 0 R /StructTreeRoot 12 0 R",
        "/StructTreeRoot 12 0 R",
        "/Outlines << /First 99 0 R >>",
    ];

    /// <summary>Gets one entry: which destination, action and element it has, whether it is open and which children it has.</summary>
    private static Gen<Entry> Item =>
        Gen.Select(Gen.Int[0, Destinations.Length - 1], Gen.Int[0, Actions.Length - 1], Gen.Int[0, Elements.Length - 1], Gen.Bool, Gen.Bool)
            .Select(static (destination, action, element, open, linked) => new Entry(destination, action, element, open, linked));

    /// <summary>The carried outline can be read, whatever the two outlines hold.</summary>
    [Test]
    public void CarriedEntriesFormAReadableOutline() =>
        Gen.Select(Item.Array[Entries], Gen.Int[0, Targets.Length - 1], Gen.Bool).Sample(
            static (entries, shape, atEnd) =>
            {
                using var source = PdfDocumentReader.Open(Source(entries), null);
                using var target = PdfDocumentReader.Open(Target(shape), null);
                PdfDocumentPageOperations.InsertPages(target, atEnd ? 1 : 0, source, [0]);
                return target.PageCount == 1 + 1 && PdfDocumentNavigation.GetOutline(target) is not null;
            },
            iter: Samples);

    /// <summary>A source without an outline leaves the target's outline as it was, wherever its pages go.</summary>
    [Test]
    public void ASourceWithoutAnOutlineAddsNone() =>
        Gen.Select(Gen.Int[0, Targets.Length - 1], Gen.Bool, Gen.Int[1, Entries]).Sample(
            static (shape, atEnd, copies) =>
            {
                using var source = PdfDocumentReader.Open(Target(0), null);
                using var target = PdfDocumentReader.Open(Target(shape), null);
                var before = PdfDocumentNavigation.GetOutline(target).Select(static item => item.Title).ToArray();
                PdfDocumentPageOperations.InsertPages(target, atEnd ? 1 : 0, source, [.. Enumerable.Repeat(0, copies)]);
                return PdfDocumentNavigation.GetOutline(target).Select(static item => item.Title).SequenceEqual(before);
            },
            iter: Samples);

    /// <summary>Writes a tagged two page file whose outline has the generated entries.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The file.</returns>
    private static byte[] Source(Entry[] entries)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R /MarkInfo << /Marked true >> /StructTreeRoot 15 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 16 0 R >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /Outlines /First 8 0 R >>",
            "<< /Type /StructElem /S /P /P 15 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 15 0 R /Pg 4 0 R >>",
        };
        for (var i = 0; i < Entries; i++)
        {
            objects.Add(Write(entries, i));
        }

        objects.Add("<< /Type /StructTreeRoot /K [6 0 R 7 0 R] /ParentTree << /Nums [0 [6 0 R]] >> >>");
        objects.Add(MiniPdf.Stream(string.Empty, "/P << /MCID 0 >> BDC EMC"));
        return MiniPdf.Build([.. objects]);
    }

    /// <summary>Writes one entry. Entries 3 and 4 are under entry 0, and entries 5 and 6 under entry 3.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="index">Which entry.</param>
    /// <returns>The entry.</returns>
    private static string Write(Entry[] entries, int index)
    {
        var entry = entries[index];
        var child = index switch
        {
            0 => Top,
            Top => Top + Top - 1,
            _ => 0,
        };
        var kids = child > 0 && entry.Linked ? string.Create(CultureInfo.InvariantCulture, $"/First {FirstEntry + child} 0 R") : string.Empty;
        var last = index is Top - 1 or Top + 1 or Entries - 1;
        var next = last ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Next {FirstEntry + index + 1} 0 R");
        return $"<< /Title (t) {Destinations[entry.Destination]} {Actions[entry.Action]} {Elements[entry.Element]} {(entry.Open ? "/Count 1" : "/Count -1")} {kids} {next} >>";
    }

    /// <summary>Writes a one page file with an outline of the chosen shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The file.</returns>
    private static byte[] Target(int shape) =>
        MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {Targets[shape]} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /Outlines /First 8 0 R /Last 8 0 R /Count 1 >>",
            "<< /Type /Outlines /First 8 0 R >>",
            "<< /Type /Outlines >>",
            "<< /Type /Outlines /First 8 0 R /Last 99 0 R >>",
            "<< /Title (a) /Next 9 0 R >>",
            "<< /Title (b) >>",
            "<< /Type /Outlines /First 11 0 R >>",
            "<< /Title (loop) /Next 11 0 R >>",
            "<< /Type /StructTreeRoot >>");

    /// <summary>One generated entry.</summary>
    /// <param name="Destination">Its destination.</param>
    /// <param name="Action">Its action.</param>
    /// <param name="Element">Its structure element.</param>
    /// <param name="Open">Whether it shows its children.</param>
    /// <param name="Linked">Whether it has its children.</param>
    private sealed record Entry(int Destination, int Action, int Element, bool Open, bool Linked);
}
