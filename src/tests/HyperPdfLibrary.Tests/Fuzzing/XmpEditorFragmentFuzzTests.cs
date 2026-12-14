// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Edits packets assembled from the pieces the editor looks for, in every order.</summary>
public sealed class XmpEditorFragmentFuzzTests
{
    /// <summary>The number of generated packets.</summary>
    private const int Samples = 100_000;

    /// <summary>The most pieces in a packet.</summary>
    private const int Pieces = 14;

    /// <summary>The longest packet the editor reads.</summary>
    private const int MaxPacketLength = 1 << 24;

    /// <summary>The number of oversized packets tried.</summary>
    private const int OversizedSamples = 4;

    /// <summary>The pieces packets are made of.</summary>
    private static readonly string[] Fragments =
    [
        "<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>",
        "</r:RDF>",
        "</rdf:RDF>",
        "<rdf:Description>",
        "</rdf:Description>",
        "xmlns:p",
        "xmlns:",
        "=",
        " ",
        "\n",
        "\"",
        "'",
        "<",
        ">",
        "/",
        "/>",
        "x",
        "http://ns.adobe.com/pdf/1.3/",
        "\"http://ns.adobe.com/pdf/1.3/\"",
        "'http://purl.org/dc/elements/1.1/'",
        "xml:lang",
        " xml:lang='fr'",
        " xml:lang=\"x-default\"",
        "<rdf:li",
        "</rdf:li>",
        "<rdf:Alt",
        "</rdf:Alt>",
        "<dc:title",
        "</dc:title",
        "<dc:title>",
        "</dc:title>",
        "<pdf:Keywords",
        "</pdf:Keywords",
        "pdf:Keywords",
        "<dc:title><rdf:Alt>",
        "</rdf:Alt></dc:title>",
        "<rdf:li>",
        "<rdf:li xml:lang>",
        "<rdf:li xml:lang=x>",
        "<rdf:li xml:lang='>",
        "<rdf:li xml:lang= >",
        " pdf:Keywords='",
    ];

    /// <summary>Titles whose entry, list or tag is unusual; a question mark stands for random text.</summary>
    private static readonly string[] TitleShapes =
    [
        "<dc:title><r:Alt><r:li>?</r:li></r:Alt></dc:title>",
        "<dc:title><r:Alt><r:li xml:lang='x-default'>?</r:li></r:Alt></dc:title>",
        "<dc:title><r:Alt><r:li note='about xml:lang ?'>?</r:li></r:Alt></dc:title>",
        "<dc:title><r:Alt><r:li note='xml:lang'>?</r:li></r:Alt></dc:title>",
        "<dc:title>?</dc:title><dc:description><r:Alt/></dc:description>",
        "<dc:title/>",
        "<dc:title",
        "<dc:title ?",
        " dc:title='?",
    ];

    /// <summary>The changes made to a packet.</summary>
    private static readonly XmpChange[] Changes =
    [
        new(XmpProperty.Title, "a&<>\"'b", "fr"),
        new(XmpProperty.Title, "plain"),
        new(XmpProperty.Subject, "about", string.Empty),
        new(XmpProperty.Author, "writer"),
        new(XmpProperty.Keywords, "key"),
        new(XmpProperty.Keywords, string.Empty),
        new(XmpProperty.Title, string.Empty),
    ];

    /// <summary>Editing any run of pieces ends, and ends the same way every time.</summary>
    [Test]
    public void AnyPacketIsEditedTheSameWayEveryTime() =>
        Gen.Select(Gen.Int[0, Fragments.Length - 1].Array[0, Pieces], Gen.Int[0, Changes.Length - 1]).Sample(
            static (pieces, change) =>
            {
                var packet = Encoding.UTF8.GetBytes(string.Concat(Array.ConvertAll(pieces, static at => Fragments[at])));
                XmpChange[] changes = [Changes[change]];
                return XmpEditor.ApplyAll(packet, changes).AsSpan().SequenceEqual(XmpEditor.ApplyAll(packet, changes));
            },
            iter: Samples);

    /// <summary>Editing an unusual title ends the same way every time, and keeps a well formed packet well formed.</summary>
    [Test]
    public void OddTitleMarkupIsEditedTheSameWayEveryTime() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(TitleShapes)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Char['a', 'z'].Array[0, Pieces])).Sample(static (title, named, cut, text) =>
        {
            var packet = Encoding.UTF8.GetBytes(
                "<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description xmlns:dc='http://purl.org/dc/elements/1.1/'>"
                + title.Replace("?", new(text), StringComparison.Ordinal)
                + (cut ? string.Empty : "</r:Description></r:RDF>"));
            XmpChange[] changes = [new(XmpProperty.Title, "new", named ? "fr" : null)];
            var first = XmpEditor.ApplyAll(packet, changes);
            return first.AsSpan().SequenceEqual(XmpEditor.ApplyAll(packet, changes)) && (!XmpEditor.IsWellFormed(packet) || XmpEditor.IsWellFormed(first));
        });

    /// <summary>A wide packet with a stray byte is either refused or edited, never broken.</summary>
    [Test]
    public void StrayBytesInWidePacketsAreRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte, Gen.Const(shape.Flag()))).Sample(
            static (wide, bigEndian, stray, mark) =>
            {
                Encoding encoding = wide ? new UTF32Encoding(bigEndian, mark) : new UnicodeEncoding(bigEndian, mark);
                byte[] packet =
                [
                    .. encoding.GetPreamble(),
                    .. encoding.GetBytes("<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description/></r:RDF>"),
                    stray,
                ];
                XmpChange[] changes = [Changes[1]];
                return !XmpEditor.TryApply(packet, changes, out var edited) || edited is null || XmpEditor.IsWellFormed(edited);
            });

    /// <summary>A title is set whether its alternative can take an entry or was written empty and is replaced whole.</summary>
    [Test]
    public void EntriesJoinOnlyOpenAlternatives() =>
        Gen.Bool.Sample(static empty =>
        {
            var packet = Encoding.UTF8.GetBytes(
                "<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description xmlns:dc='http://purl.org/dc/elements/1.1/'>"
                + $"<dc:title>{(empty ? "<r:Alt/>" : "<r:Alt></r:Alt>")}</dc:title></r:Description></r:RDF>");
            XmpChange[] changes = [Changes[1]];
            var applied = XmpEditor.TryApply(packet, changes, out var edited);
            return applied && edited is not null && Encoding.UTF8.GetString(edited).Contains(">plain<", StringComparison.Ordinal);
        });

    /// <summary>A value holding a character XML cannot hold leaves the packet alone.</summary>
    [Test]
    public void UnwritableChangesAreRefused() =>
        Gen.Select(Gen.Char['a', 'z'].Array[0, Pieces], Gen.Int[0, ' ' - 1], Gen.Bool, Gen.Int[0, Pieces]).Sample(
            static (letters, control, spoiled, at) =>
            {
                var packet = "<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description/></r:RDF>"u8.ToArray();
                var text = new string(letters);
                var value = spoiled ? text.Insert(at % (text.Length + 1), char.ToString((char)control)) : $"{text}.";

                // XML 1.0 allows only tab, line feed and carriage return below a space.
                var allowed = !spoiled || control is '\t' or '\n' or '\r';
                XmpChange[] changes = [new(XmpProperty.Creator, value)];
                return XmpEditor.TryApply(packet, changes, out var edited) == allowed && edited is not null == allowed;
            },
            iter: Samples);

    /// <summary>A namespace URI is matched to its prefix only when a declaration names it.</summary>
    [Test]
    public void OnlyADeclarationNamesAPrefix() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("xmlns:p=", "xmlns:p =  ", "note=", "xmlns:=", "=")),
            Gen.Const(shape.Flag()),
            Gen.Char['a', 'z'].Array[1, Pieces])).Sample(static (declaration, emptied, text) =>
        {
            var packet = Encoding.UTF8.GetBytes(
                $"<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description {declaration}'http://ns.adobe.com/pdf/1.3/'></r:Description></r:RDF>");
            XmpChange[] changes = [new(XmpProperty.Keywords, emptied ? string.Empty : new(text))];
            var first = XmpEditor.ApplyAll(packet, changes);
            return first.AsSpan().SequenceEqual(XmpEditor.ApplyAll(packet, changes)) && (!XmpEditor.IsWellFormed(packet) || XmpEditor.IsWellFormed(first));
        });

    /// <summary>A packet longer than the limit is neither read nor edited.</summary>
    [Test]
    public void OversizedPacketsAreRefused() =>
        Gen.Int[1, Pieces].Sample(
            static extra =>
            {
                var packet = new byte[MaxPacketLength + extra];
                XmpChange[] changes = [Changes[1]];
                return !XmpEditor.IsWellFormed(packet) && !XmpEditor.TryApply(packet, changes, out _);
            },
            iter: OversizedSamples,
            threads: 1);
}
