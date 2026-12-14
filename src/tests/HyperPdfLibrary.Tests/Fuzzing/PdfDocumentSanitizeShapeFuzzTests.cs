// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Sanitizes files with every mix of scripts, attachments, comments and names, and checks only what was asked for is gone.</summary>
public sealed class PdfDocumentSanitizeShapeFuzzTests
{
    /// <summary>The most annotations generated.</summary>
    private const int MostNotes = 3;

    /// <summary>The object number of the first annotation.</summary>
    private const int FirstNote = 5;

    /// <summary>The object number of the metadata stream.</summary>
    private const int MetadataObject = 4;

    /// <summary>The highest PDF/A part claimed, whose files keep their application data.</summary>
    private const int LastPart = 4;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 1500;

    /// <summary>The additional action triggers of the files.</summary>
    private static readonly string[] Triggers = ["O", "C", "K"];

    /// <summary>The actions of a dictionary: none, one of its own and additional ones.</summary>
    private static readonly Gen<Actions> ActionSets = Gen.Select(
        Gen.Enum<ActionKind>(),
        Gen.Enum<ActionKind>().Array[0, Triggers.Length],
        Gen.Bool,
        static (own, triggers, additional) => new Actions(own, triggers, additional));

    /// <summary>An annotation of any kind with any actions, written in place or as its own object.</summary>
    private static readonly Gen<Note> Notes = Gen.Select(Gen.Enum<NoteKind>(), ActionSets, Gen.Bool, static (kind, actions, indirect) => new Note(kind, actions, indirect));

    /// <summary>A whole file.</summary>
    private static readonly Gen<Shape> Shapes = Gen.Select(
        Gen.Select(ActionSets, Gen.Enum<ActionKind>(), ActionSets),
        Gen.Select(Notes.Array[0, MostNotes], Gen.Enum<NotesPlace>()),
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool),
        Gen.Int[0, LastPart],
        static (actions, notes, catalog, part) => new Shape(
            actions.Item1,
            actions.Item2,
            actions.Item3,
            notes.Item1,
            notes.Item2,
            catalog.Item1,
            catalog.Item2,
            catalog.Item3,
            part));

    /// <summary>What to remove, sometimes everything.</summary>
    private static readonly Gen<PdfSanitizeOptions> Options = Gen.OneOf(
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, static (metadata, scripts, attachments, comments) => new PdfSanitizeOptions(metadata, scripts, attachments, comments)),
        Gen.Const(true).Select(static _ => PdfSanitizeOptions.All));

    /// <summary>An action.</summary>
    private enum ActionKind
    {
        /// <summary>No action.</summary>
        None = 0,

        /// <summary>A script.</summary>
        Script = 1,

        /// <summary>A jump to a page.</summary>
        GoTo = 2,
    }

    /// <summary>A kind of annotation.</summary>
    private enum NoteKind
    {
        /// <summary>A link.</summary>
        Link = 0,

        /// <summary>A form widget.</summary>
        Widget = 1,

        /// <summary>A comment.</summary>
        Text = 2,

        /// <summary>A file attached to a page.</summary>
        FileAttachment = 3,

        /// <summary>A number where a dictionary belongs.</summary>
        NotADictionary = 4,
    }

    /// <summary>Where the page's annotation array is.</summary>
    private enum NotesPlace
    {
        /// <summary>The page has none.</summary>
        Absent = 0,

        /// <summary>In the page.</summary>
        InPage = 1,

        /// <summary>In its own object.</summary>
        OwnObject = 2,
    }

    /// <summary>After sanitizing, nothing that was asked to go is left, and what was not asked for stays.</summary>
    [Test]
    public void OnlyWhatWasAskedIsRemoved() =>
        Gen.Select(Shapes, Options).Sample(
            static (shape, options) =>
            {
                using var document = PdfDocumentReader.Open(Build(shape), null);
                _ = PdfDocumentSanitizer.Sanitize(document, options);
                var page = PdfDocumentPages.GetPage(document, 0).Dictionary;
                return ActionsMatch(document, document.Catalog, shape.CatalogActions, options.Scripts)
                    && ActionsMatch(document, page, shape.PageActions, options.Scripts)
                    && NotesMatch(page, shape, options)
                    && CatalogMatches(document, shape, options);
            },
            iter: Samples);

    /// <summary>Checks a dictionary's actions: scripts go when asked and everything else stays.</summary>
    /// <param name="document">The document.</param>
    /// <param name="owner">The dictionary.</param>
    /// <param name="actions">What it had.</param>
    /// <param name="scripts">Whether scripts were to go.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool ActionsMatch(PdfDocument document, PdfDictionary owner, Actions actions, bool scripts)
    {
        if (!Kept(owner.GetDictionary(KnownName.A), actions.Own, scripts))
        {
            return false;
        }

        var triggers = owner.GetDictionary(KnownName.AA);
        for (var i = 0; i < Triggers.Length; i++)
        {
            var kind = actions.Additional && i < actions.Triggers.Length ? actions.Triggers[i] : ActionKind.None;
            if (!Kept(triggers?.GetDictionary(document.Objects.Names.Intern(Encoding.ASCII.GetBytes(Triggers[i]))), kind, scripts))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks one action.</summary>
    /// <param name="action">What is there now.</param>
    /// <param name="was">What was there.</param>
    /// <param name="scripts">Whether scripts were to go.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool Kept(PdfDictionary? action, ActionKind was, bool scripts) =>
        (action is not null) == (was == ActionKind.GoTo || (was == ActionKind.Script && !scripts));

    /// <summary>Checks the annotations left on the page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shape">The file.</param>
    /// <param name="options">What was to go.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool NotesMatch(PdfDictionary page, Shape shape, PdfSanitizeOptions options)
    {
        var expected = shape.Place == NotesPlace.Absent ? [] : shape.Notes.Where(note => Stays(note.Kind, options)).ToList();
        var notes = page.GetArray(KnownName.Annots);
        if ((notes?.Count ?? 0) != expected.Count)
        {
            return false;
        }

        return expected.Select((note, i) => KeepsScript(notes!.GetDictionary(i), note, options)).All(static matches => matches);
    }

    /// <summary>Checks that a kept annotation still has its script exactly when scripts were to stay.</summary>
    /// <param name="found">The annotation now, when it is a dictionary.</param>
    /// <param name="note">The annotation generated.</param>
    /// <param name="options">What was to go.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool KeepsScript(PdfDictionary? found, Note note, PdfSanitizeOptions options)
    {
        var script = found?.GetDictionary(KnownName.A)?.IsName(KnownName.S, KnownName.JavaScript) == true;
        return script == (note.Kind != NoteKind.NotADictionary && note.Actions.Own == ActionKind.Script && !options.Scripts);
    }

    /// <summary>Determines whether an annotation is kept.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="options">What is to go.</param>
    /// <returns><see langword="true"/> when it stays.</returns>
    private static bool Stays(NoteKind kind, PdfSanitizeOptions options) => kind switch
    {
        NoteKind.Text => !options.Comments,
        NoteKind.FileAttachment => !options.Attachments && !options.Comments,
        _ => true,
    };

    /// <summary>Checks the catalog's names, associated files, open action and application data.</summary>
    /// <param name="document">The document.</param>
    /// <param name="shape">The file.</param>
    /// <param name="options">What was to go.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool CatalogMatches(PdfDocument document, Shape shape, PdfSanitizeOptions options)
    {
        var catalog = document.Catalog;
        var pageData = PdfDocumentPages.GetPage(document, 0).Dictionary.ContainsKey(KnownName.PieceInfo);
        return pageData != options.Metadata
            && NamesMatch(catalog.GetDictionary(KnownName.Names), shape, options)
            && catalog.ContainsKey(KnownName.AF) == (shape.Associated && !options.Attachments)
            && catalog.ContainsKey(KnownName.PieceInfo) == (shape.PieceInfo && (!options.Metadata || shape.Part == LastPart))
            && Kept(catalog.GetDictionary(KnownName.OpenAction), shape.OpenAction, options.Scripts);
    }

    /// <summary>Checks the script and attached file names.</summary>
    /// <param name="names">The name dictionary now.</param>
    /// <param name="shape">The file.</param>
    /// <param name="options">What was to go.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool NamesMatch(PdfDictionary? names, Shape shape, PdfSanitizeOptions options)
    {
        var scripts = names?.ContainsKey(KnownName.JavaScript) == true;
        var files = names?.ContainsKey(KnownName.EmbeddedFiles) == true;
        return scripts == (shape.Named && !options.Scripts) && files == (shape.Named && !options.Attachments);
    }

    /// <summary>Writes a dictionary's action entries.</summary>
    /// <param name="actions">The actions.</param>
    /// <returns>The entries.</returns>
    private static string Write(Actions actions)
    {
        var entries = new StringBuilder();
        _ = entries.Append(actions.Own == ActionKind.None ? string.Empty : $" /A {Write(actions.Own)}");
        if (!actions.Additional)
        {
            return entries.ToString();
        }

        _ = entries.Append(" /AA <<");
        for (var i = 0; i < actions.Triggers.Length; i++)
        {
            _ = entries.Append(actions.Triggers[i] == ActionKind.None ? string.Empty : $" /{Triggers[i]} {Write(actions.Triggers[i])}");
        }

        return entries.Append(" >>").ToString();
    }

    /// <summary>Writes an action.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The dictionary.</returns>
    private static string Write(ActionKind kind) => kind == ActionKind.Script ? "<< /S /JavaScript /JS (x) >>" : "<< /S /GoTo /D [3 0 R /Fit] >>";

    /// <summary>Writes an annotation's body.</summary>
    /// <param name="note">The annotation.</param>
    /// <returns>The body.</returns>
    private static string Write(Note note) =>
        note.Kind == NoteKind.NotADictionary ? "7" : $"<< /Type /Annot /Subtype /{note.Kind} /Rect [0 0 1 1]{Write(note.Actions)} >>";

    /// <summary>Writes an XMP packet claiming a PDF/A part.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The packet.</returns>
    private static string Packet(int part)
    {
        const string Start = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">";
        const string Claim = "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"";
        return string.Create(CultureInfo.InvariantCulture, $"{Start}{Claim} pdfaid:part=\"{part}\"/></rdf:RDF></x:xmpmeta>");
    }

    /// <summary>Builds the file.</summary>
    /// <param name="shape">What it holds.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Shape shape)
    {
        var open = shape.OpenAction == ActionKind.None ? string.Empty : $" /OpenAction {Write(shape.OpenAction)}";
        var names = shape.Named ? " /Names << /JavaScript << /Names [] >> /EmbeddedFiles << /Names [] >> >>" : string.Empty;
        var associated = shape.Associated ? " /AF []" : string.Empty;
        var piece = shape.PieceInfo ? " /PieceInfo << >>" : string.Empty;
        var metadata = shape.Part == 0 ? string.Empty : " /Metadata 4 0 R";
        var references = new List<string>(shape.Notes.Length);
        var indirect = new List<string>();
        foreach (var note in shape.Notes)
        {
            if (!note.Indirect)
            {
                references.Add(Write(note));
                continue;
            }

            references.Add(string.Create(CultureInfo.InvariantCulture, $"{FirstNote + indirect.Count} 0 R"));
            indirect.Add(Write(note));
        }

        var array = $"[{string.Join(' ', references)}]";
        var annotations = shape.Place switch
        {
            NotesPlace.InPage => $" /Annots {array}",
            NotesPlace.OwnObject => string.Create(CultureInfo.InvariantCulture, $" /Annots {FirstNote + indirect.Count} 0 R"),
            _ => string.Empty,
        };
        var packet = Packet(shape.Part);
        return MiniPdf.Build(
        [
            $"<< /Type /Catalog /Pages 2 0 R{open}{names}{associated}{piece}{metadata}{Write(shape.CatalogActions)} >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /PieceInfo << >>{annotations}{Write(shape.PageActions)} >>",
            MiniPdf.Stream("/Type /Metadata /Subtype /XML", packet),
            .. indirect,
            array,
        ]);
    }

    /// <summary>The actions of one dictionary.</summary>
    /// <param name="Own">Its own action.</param>
    /// <param name="Triggers">Its additional actions, by trigger.</param>
    /// <param name="Additional">Whether it has the additional action dictionary.</param>
    private sealed record Actions(ActionKind Own, ActionKind[] Triggers, bool Additional);

    /// <summary>A generated annotation.</summary>
    /// <param name="Kind">What it is.</param>
    /// <param name="Actions">Its actions.</param>
    /// <param name="Indirect">Whether it is its own object.</param>
    private sealed record Note(NoteKind Kind, Actions Actions, bool Indirect);

    /// <summary>A generated file.</summary>
    /// <param name="CatalogActions">The catalog's actions.</param>
    /// <param name="OpenAction">The action run on opening.</param>
    /// <param name="PageActions">The page's actions.</param>
    /// <param name="Notes">The annotations.</param>
    /// <param name="Place">Where their array is.</param>
    /// <param name="Named">Whether the catalog names scripts and files.</param>
    /// <param name="Associated">Whether the catalog has associated files.</param>
    /// <param name="PieceInfo">Whether the catalog has application data.</param>
    /// <param name="Part">The PDF/A part claimed, or 0 for no metadata.</param>
    private sealed record Shape(
        Actions CatalogActions,
        ActionKind OpenAction,
        Actions PageActions,
        Note[] Notes,
        NotesPlace Place,
        bool Named,
        bool Associated,
        bool PieceInfo,
        int Part);
}
