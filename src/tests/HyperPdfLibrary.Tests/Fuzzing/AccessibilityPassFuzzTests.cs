// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the catalog entries the accessibility pass fills in, over generated catalogs, metadata and information.</summary>
public sealed class AccessibilityPassFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 600;

    /// <summary>The number of the metadata stream.</summary>
    private const int MetadataNumber = 4;

    /// <summary>The number of the indirect viewer preferences.</summary>
    private const int PreferencesNumber = 5;

    /// <summary>The number of the structure tree root.</summary>
    private const int TreeNumber = 6;

    /// <summary>The bytes cut from a damaged packet, enough to lose its closing tags.</summary>
    private const int Damage = 40;

    /// <summary>The language option values.</summary>
    private static readonly string?[] Languages = [null, string.Empty, "fr"];

    /// <summary>The PDF/A parts an XMP packet claims, zero for none.</summary>
    private static readonly int[] Parts = [0, 2, 4];

    /// <summary>The kinds of XMP packet.</summary>
    private enum Packet
    {
        /// <summary>No metadata stream.</summary>
        None = 0,

        /// <summary>A packet with neither a title nor a language.</summary>
        Bare = 1,

        /// <summary>A packet with a title and a language.</summary>
        Full = 2,

        /// <summary>A packet cut off before its end.</summary>
        Damaged = 3,

        /// <summary>A packet with junk after its end.</summary>
        Trailing = 4,

        /// <summary>A packet held in the catalog by value, which only an edit in memory can do.</summary>
        Direct = 5,

        /// <summary>A packet with no description to put a title in.</summary>
        Hollow = 6,
    }

    /// <summary>The kinds of entry.</summary>
    private enum Entry
    {
        /// <summary>Not present.</summary>
        None = 0,

        /// <summary>A direct value that lacks what is looked for.</summary>
        Empty = 1,

        /// <summary>A direct value that holds what is looked for.</summary>
        Set = 2,

        /// <summary>An indirect value that lacks what is looked for.</summary>
        IndirectEmpty = 3,

        /// <summary>An indirect value that holds what is looked for.</summary>
        IndirectSet = 4,
    }

    /// <summary>How the trailer names the catalog.</summary>
    private enum Root
    {
        /// <summary>By reference.</summary>
        Reference = 0,

        /// <summary>By a reference to something other than a dictionary.</summary>
        Broken = 1,

        /// <summary>By value.</summary>
        Direct = 2,
    }

    /// <summary>A language is never removed, a title is shown, and a structure tree is marked.</summary>
    [Test]
    public void MissingEntriesAreFilled()
    {
        var shapes = Gen.Select(
            Gen.Select(Gen.Bool, Gen.OneOf(Languages), Gen.Enum<Packet>(), Gen.OneOf(Parts)),
            Gen.Select(Gen.Enum<Entry>(), Gen.Enum<Entry>(), Gen.Enum<Entry>(), Gen.Bool),
            Gen.Enum<Root>(),
            static (metadata, entries, root) => new Shape(
                metadata.Item1,
                metadata.Item2,
                metadata.Item3,
                metadata.Item4,
                entries.Item1,
                entries.Item2,
                entries.Item3,
                entries.Item4,
                root));
        shapes.Sample(Fills, iter: Samples);
    }

    /// <summary>Runs the pass over one generated document.</summary>
    /// <param name="shape">The document.</param>
    /// <returns><see langword="true"/> when the catalog holds what it should.</returns>
    private static bool Fills(Shape shape)
    {
        using var document = PdfDocumentReader.Open(Build(shape), null);
        var store = document.Objects;
        AddInformation(store, shape.Information);
        Replace(store, shape.Root);
        if (shape.Packet == Packet.Direct)
        {
            var packet = new PdfStream(new(store), Encoding.UTF8.GetBytes(Metadata(Packet.Bare, shape.Part)));
            document.Catalog.Set(KnownName.Metadata, PdfValue.FromStream(packet));
        }

        AccessibilityPass.Run(document, PdfOptimizeOptions.KeepQuality with { Language = shape.Language }, new());
        return shape.Root != Root.Reference || IsFilled(document, shape);
    }

    /// <summary>Checks the catalog after the pass.</summary>
    /// <param name="document">The document.</param>
    /// <param name="shape">How it was built.</param>
    /// <returns><see langword="true"/> when the catalog holds what it should.</returns>
    private static bool IsFilled(PdfDocument document, in Shape shape)
    {
        var catalog = document.Catalog;
        var keeps = !shape.HasLanguage || catalog.GetText(KnownName.Lang) == "de";
        var marks = !shape.Tree || catalog.GetDictionary(KnownName.MarkInfo)!.GetBoolean(OptimizerNames.Marked, false);
        var titled = shape.Information is Entry.Set or Entry.IndirectSet || shape.Packet == Packet.Full;
        var shows = !titled || catalog.GetDictionary(KnownName.ViewerPreferences)!.GetBoolean(OptimizerNames.DisplayDocTitle, false);
        return keeps && marks && shows;
    }

    /// <summary>Puts an /Info dictionary in the trailer.</summary>
    /// <param name="store">The store.</param>
    /// <param name="information">The kind.</param>
    private static void AddInformation(PdfObjectStore store, Entry information)
    {
        if (information == Entry.None)
        {
            return;
        }

        var dictionary = new PdfDictionary(store);
        if (information is Entry.Set or Entry.IndirectSet)
        {
            dictionary.Set(KnownName.Title, PdfValue.FromString("Report"u8.ToArray()));
        }

        var value = PdfValue.FromDictionary(dictionary);
        store.Trailer.Set(KnownName.Info, information is Entry.Empty or Entry.Set ? value : PdfValue.FromReference(StoreEditing.Add(store, value)));
    }

    /// <summary>Changes how the trailer names the catalog.</summary>
    /// <param name="store">The store.</param>
    /// <param name="root">The kind.</param>
    private static void Replace(PdfObjectStore store, Root root)
    {
        if (root == Root.Reference)
        {
            return;
        }

        var value = root == Root.Broken
            ? PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromInteger(1)))
            : PdfValue.FromDictionary(new(store));
        store.Trailer.Set(KnownName.Root, value);
    }

    /// <summary>Builds a document.</summary>
    /// <param name="shape">What it holds.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(in Shape shape)
    {
        var catalog = new StringBuilder("<< /Type /Catalog /Pages 2 0 R");
        _ = catalog.Append(shape.HasLanguage ? " /Lang (de)" : string.Empty);
        _ = catalog.Append(shape.Packet == Packet.None ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Metadata {MetadataNumber} 0 R"));
        _ = catalog.Append(Preferences(shape.Preferences));
        _ = catalog.Append(shape.Tree ? string.Create(CultureInfo.InvariantCulture, $" /StructTreeRoot {TreeNumber} 0 R") : string.Empty);
        _ = catalog.Append(Mark(shape.Mark)).Append(" >>");
        var packet = Metadata(shape.Packet, shape.Part);
        return MiniPdf.Build(
            catalog.ToString(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n{packet}\nendstream"),
            shape.Preferences == Entry.IndirectSet ? "<< /DisplayDocTitle true >>" : "<< >>",
            "<< /Type /StructTreeRoot >>");
    }

    /// <summary>Writes the /ViewerPreferences entry.</summary>
    /// <param name="entry">The kind.</param>
    /// <returns>The entry.</returns>
    private static string Preferences(Entry entry) => entry switch
    {
        Entry.None => string.Empty,
        Entry.Empty => " /ViewerPreferences << >>",
        Entry.Set => " /ViewerPreferences << /DisplayDocTitle true >>",
        _ => string.Create(CultureInfo.InvariantCulture, $" /ViewerPreferences {PreferencesNumber} 0 R"),
    };

    /// <summary>Writes the /MarkInfo entry.</summary>
    /// <param name="entry">The kind.</param>
    /// <returns>The entry.</returns>
    private static string Mark(Entry entry) => entry switch
    {
        Entry.None => string.Empty,
        Entry.Set or Entry.IndirectSet => " /MarkInfo << /Marked true >>",
        _ => " /MarkInfo << /Marked false >>",
    };

    /// <summary>Writes an XMP packet.</summary>
    /// <param name="packet">The kind.</param>
    /// <param name="part">The PDF/A part it claims, or zero.</param>
    /// <returns>The packet.</returns>
    private static string Metadata(Packet packet, int part)
    {
        if (packet == Packet.Hollow)
        {
            return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>";
        }

        var text = new StringBuilder("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">");
        _ = text.Append("<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">");
        _ = text.Append(part == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"<pdfaid:part>{part}</pdfaid:part>"));
        if (packet is Packet.Full or Packet.Damaged or Packet.Trailing)
        {
            _ = text.Append("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Title</rdf:li></rdf:Alt></dc:title>");
            _ = text.Append("<dc:language><rdf:Bag><rdf:li>nl</rdf:li></rdf:Bag></dc:language>");
        }

        _ = text.Append("</rdf:Description></rdf:RDF></x:xmpmeta>");
        _ = text.Append(packet == Packet.Trailing ? "<" : string.Empty);
        return packet == Packet.Damaged ? text.ToString(0, text.Length - Damage) : text.ToString();
    }

    /// <summary>What a generated document holds.</summary>
    /// <param name="HasLanguage">Whether the catalog has a language.</param>
    /// <param name="Language">The language option.</param>
    /// <param name="Packet">The XMP packet.</param>
    /// <param name="Part">The PDF/A part claimed.</param>
    /// <param name="Information">The /Info dictionary.</param>
    /// <param name="Preferences">The viewer preferences.</param>
    /// <param name="Mark">The mark information.</param>
    /// <param name="Tree">Whether there is a structure tree.</param>
    /// <param name="Root">How the catalog is named.</param>
    private sealed record Shape(bool HasLanguage, string? Language, Packet Packet, int Part, Entry Information, Entry Preferences, Entry Mark, bool Tree, Root Root);
}
