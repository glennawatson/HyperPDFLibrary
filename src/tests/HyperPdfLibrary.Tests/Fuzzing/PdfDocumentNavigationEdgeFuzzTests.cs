// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Generates links, outlines, labels, boxes, names and movies with parts present or missing, and checks what is read.</summary>
public sealed class PdfDocumentNavigationEdgeFuzzTests
{
    /// <summary>The most links or outline entries generated.</summary>
    private const int MostEntries = 4;

    /// <summary>The most steps of a box edit.</summary>
    private const int MostSteps = 6;

    /// <summary>The object number of the first generated annotation or outline entry.</summary>
    private const int FirstEntry = 5;

    /// <summary>The longest random name.</summary>
    private const int LongestName = 8;

    /// <summary>The values of an aspect ratio.</summary>
    private const int AspectValues = 2;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 600;

    /// <summary>A page with annotations in object 4.</summary>
    private const string AnnotatedPage = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots 4 0 R >>";

    /// <summary>A page tree of one page, object 3.</summary>
    private const string PageTree = "<< /Type /Pages /Count 1 /Kids [3 0 R] >>";

    /// <summary>A one page file.</summary>
    private static readonly string[] OnePage = ["<< /Type /Catalog /Pages 2 0 R >>", PageTree, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>"];

    /// <summary>A random word.</summary>
    private static readonly Gen<string> Words = Gen.Char['a', 'z'].Array[1, LongestName].Select(static letters => new string(letters));

    /// <summary>A link or other annotation with any action and destination.</summary>
    private static readonly Gen<Annotation> Annotations = Gen.Select(
        Gen.Enum<ActionEntry>(),
        Gen.Enum<DestinationEntry>(),
        Gen.Bool,
        Gen.Bool,
        static (action, destination, link, placed) => new Annotation(action, destination, link, placed));

    /// <summary>An outline entry with or without a title and a count.</summary>
    private static readonly Gen<Entry> Entries = Gen.Select(Gen.Bool, Gen.Int[-MostEntries, MostEntries], static (titled, count) => new Entry(titled, count));

    /// <summary>The action of an annotation.</summary>
    private enum ActionEntry
    {
        /// <summary>No action.</summary>
        None = 0,

        /// <summary>A go-to with a destination.</summary>
        GoTo = 1,

        /// <summary>A go-to with no destination.</summary>
        EmptyGoTo = 2,

        /// <summary>A go-to a missing object.</summary>
        BrokenGoTo = 3,

        /// <summary>A web address.</summary>
        Uri = 4,

        /// <summary>A script.</summary>
        Script = 5,

        /// <summary>A form reset.</summary>
        ResetForm = 6,

        /// <summary>An action the library does not know.</summary>
        Unknown = 7,

        /// <summary>A script action with no script.</summary>
        MissingScript = 8,
    }

    /// <summary>The /Dest of an annotation.</summary>
    private enum DestinationEntry
    {
        /// <summary>No destination.</summary>
        None = 0,

        /// <summary>The page.</summary>
        Page = 1,

        /// <summary>A missing object.</summary>
        Missing = 2,

        /// <summary>A name the file does not define.</summary>
        UnknownName = 3,
    }

    /// <summary>How a list is read.</summary>
    private enum Route
    {
        /// <summary>The blocking reader.</summary>
        Blocking = 0,

        /// <summary>The async reader with the objects in memory.</summary>
        Ready = 1,

        /// <summary>The async reader waiting for the objects.</summary>
        Waiting = 2,

        /// <summary>The async reader with a cancelled token.</summary>
        Cancelled = 3,
    }

    /// <summary>A movie's poster entry.</summary>
    private enum PosterEntry
    {
        /// <summary>No entry.</summary>
        None = 0,

        /// <summary>A true value.</summary>
        Yes = 1,

        /// <summary>A false value.</summary>
        No = 2,

        /// <summary>A number, which is not a truth value and so asks for the poster.</summary>
        Number = 3,
    }

    /// <summary>
    /// A link is listed when its action or destination leads somewhere, whichever way the page is read, and a second read
    /// gives the same list.
    /// </summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task LinksAreListedWhenTheyLeadSomewhere(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(Annotations.Array[0, MostEntries], Gen.Const(shape.Pick(Enum.GetValues<Route>())))).SampleAsync(
            async (annotations, route) =>
            {
                var references = string.Join(' ', Enumerable.Range(FirstEntry, annotations.Length).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
                var bytes = MiniPdf.Build(["<< /Type /Catalog /Pages 2 0 R >>", PageTree, AnnotatedPage, $"[{references}]", .. annotations.Select(Write)]);
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(bytes);
                using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                _ = PdfDocumentPages.GetPage(document, 0);
                if (route == Route.Cancelled)
                {
                    using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    await cancelled.CancelAsync();
                    var refused = PdfDocumentLinks.GetLinksAsync(document, 0, cancelled.Token);

                    // Objects already in memory need no loading, so the refusal comes from reading them.
                    using var memory = PdfDocumentReader.Open(bytes, null);
                    var read = PdfDocumentLinks.GetLinksAsync(memory, 0, cancelled.Token);
                    return await IsCancelled(refused) && await IsCancelled(read);
                }

                if (route == Route.Waiting)
                {
                    source.Pause();
                }

                var pending = route == Route.Blocking ? new(Links(document)) : PdfDocumentLinks.GetLinksAsync(document, 0, cancellationToken);
                var waited = !pending.IsCompleted;
                source.Resume();
                var links = await pending;
                var again = await PdfDocumentLinks.GetLinksAsync(document, 0, cancellationToken);
                return waited == (route == Route.Waiting) && links.Count == annotations.Count(Leads) && ReferenceEquals(links, again);
            },
            iter: Samples);

    /// <summary>A file's outline entries are read whichever way, with their open state, and a file without an outline has none.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OutlineEntriesAreReadInOrder(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Entries.Array[0, MostEntries],
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Enum.GetValues<Route>())))).SampleAsync(
            async (entries, outlined, route) =>
            {
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(OutlineFile(entries, outlined));
                using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                if (route == Route.Cancelled)
                {
                    using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    await cancelled.CancelAsync();
                    return await IsCancelled(PdfDocumentNavigation.GetOutlineAsync(document, cancelled.Token));
                }

                if (route == Route.Waiting)
                {
                    source.Pause();
                }

                var pending = route == Route.Blocking ? new(Outline(document)) : PdfDocumentNavigation.GetOutlineAsync(document, cancellationToken);
                source.Resume();
                var items = await pending;
                var expected = outlined ? entries : [];
                return items.Select(static item => new Entry(item.Title.Length != 0, item.IsOpen ? 1 : 0))
                    .SequenceEqual(expected.Select(static entry => new Entry(entry.Titled, entry.Count > 0 ? 1 : 0)));
            },
            iter: Samples);

    /// <summary>The first letter of a label style chooses the style; any other letter is none.</summary>
    [Test]
    public void LabelLettersChooseTheStyle() =>
        Gen.OneOf(Gen.Char.AlphaNumeric, Gen.OneOf(Gen.Const('D'), Gen.Const('R'), Gen.Const('r'), Gen.Const('A'), Gen.Const('a'))).Sample(
            static letter =>
            {
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build($"<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /{letter} >>] >> >>", OnePage[1], OnePage[2]),
                    null);
                var expected = letter switch
                {
                    'D' => PdfPageLabelStyle.Decimal,
                    'R' => PdfPageLabelStyle.UpperRoman,
                    'r' => PdfPageLabelStyle.LowerRoman,
                    'A' => PdfPageLabelStyle.UpperLetters,
                    'a' => PdfPageLabelStyle.LowerLetters,
                    _ => PdfPageLabelStyle.None,
                };
                return PdfDocumentPageLabels.GetRanges(document)[0].Style == expected;
            },
            iter: Samples);

    /// <summary>A box is in the page exactly when the last step on it set it.</summary>
    [Test]
    public void BoxesHoldWhatWasLastDone() =>
        Gen.Select(Gen.OneOf(Gen.Const(PdfPageBox.Crop), Gen.Const(PdfPageBox.Bleed), Gen.Const(PdfPageBox.Trim), Gen.Const(PdfPageBox.Art)), Gen.Bool.Array[1, MostSteps]).Sample(
            static (box, sets) =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage), null);
                foreach (var set in sets)
                {
                    if (set)
                    {
                        _ = PdfDocumentPageBoxes.SetBox(document, 0, box, new(0, 0, 1, 1));
                        continue;
                    }

                    PdfDocumentPageBoxes.ClearBox(document, 0, box);
                }

                var name = box switch
                {
                    PdfPageBox.Crop => KnownName.CropBox,
                    PdfPageBox.Bleed => KnownName.BleedBox,
                    PdfPageBox.Trim => KnownName.TrimBox,
                    _ => KnownName.ArtBox,
                };
                return PdfDocumentPages.GetPage(document, 0).Dictionary.ContainsKey(name) == sets[^1];
            },
            iter: Samples);

    /// <summary>A named destination and a name tree entry of any name can be added, listed and removed.</summary>
    [Test]
    public void NamesOfAnyTextCanBeSetAndRemoved() =>
        Gen.Select(Words, Gen.OneOf(Gen.Const(PdfNameTreeKind.EmbeddedFiles), Gen.Const(PdfNameTreeKind.JavaScript)), Gen.Int).Sample(
            static (name, tree, value) =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage), null);
                PdfDocumentNamedDestinations.SetNamedDestination(document, name, new(0, PdfDestinationFit.Fit, null, null, null, null, null));
                PdfDocumentNameTrees.SetEntry(document, tree, name, PdfValue.FromInteger(value));
                var listed = PdfDocumentNamedDestinations.GetNamedDestinations(document).Count;
                return listed == 1
                    && PdfDocumentNamedDestinations.RemoveNamedDestination(document, name)
                    && PdfDocumentNameTrees.RemoveEntry(document, tree, name)
                    && !PdfDocumentNameTrees.RemoveEntry(document, tree, name)
                    && PdfDocumentNamedDestinations.GetNamedDestinations(document).Count == 0;
            },
            iter: Samples);

    /// <summary>A rendition with or without a subtype and no clip reads its subtype and no clip.</summary>
    [Test]
    public void RenditionsWithoutAClipHaveNone() =>
        Gen.Select(Gen.Bool, Words).Sample(
            static (named, subtype) =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage), null);
                var rendition = new PdfDictionary(document.Objects);
                if (named)
                {
                    rendition.Set(KnownName.S, PdfValue.FromName(document.Objects.Names.Intern(Encoding.ASCII.GetBytes(subtype))));
                }

                var read = PdfDocumentMedia.ReadRendition(document, rendition);
                return read.Clip is null && read.Subtype == (named ? subtype : string.Empty);
            },
            iter: Samples);

    /// <summary>A fit name, known or not, gives a destination on the page it names.</summary>
    [Test]
    public void AnyFitNameResolvesToItsPage() =>
        Gen.OneOf(Words, Gen.OneOf(Gen.Const("XYZ"), Gen.Const("Fit"), Gen.Const("FitH"), Gen.Const("FitV"), Gen.Const("FitR"), Gen.Const("FitB"), Gen.Const("FitBH"), Gen.Const("FitBV"))).Sample(
            static fit =>
            {
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage), null);
                var array = new PdfArray(document.Objects);
                array.Add(PdfValue.FromInteger(0));
                array.Add(PdfValue.FromName(document.Objects.Names.Intern(Encoding.ASCII.GetBytes(fit))));
                return PdfDocumentNavigation.ResolveDestination(document, PdfValue.FromArray(array))?.PageIndex == 0;
            },
            iter: Samples);

    /// <summary>A movie annotation reads whatever parts of it the file has.</summary>
    [Test]
    public void MoviesReadWithAnyParts() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Enum.GetValues<PosterEntry>())),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Int[0, MostEntries])).Sample(
            static (movie, poster, file, shape, activation, turns) =>
            {
                var entries = new StringBuilder("<< /Subtype /Movie");
                if (movie)
                {
                    _ = entries.Append(" /Movie <<").Append(file ? " /F (clip.mov)" : string.Empty);
                    _ = entries.Append(shape ? string.Create(CultureInfo.InvariantCulture, $" /Aspect [1 {turns + 1}] /Rotate {turns}") : string.Empty);
                    _ = entries.Append(poster switch { PosterEntry.Yes => " /Poster true", PosterEntry.No => " /Poster false", PosterEntry.Number => " /Poster 3", _ => string.Empty });
                    _ = entries.Append(" >>");
                }

                _ = entries.Append(activation ? " /A << >> >>" : " >>");
                using var document = PdfDocumentReader.Open(MiniPdf.Build(OnePage[0], OnePage[1], $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{entries}] >>"), null);
                var read = PdfDocumentMedia.GetMultimediaAnnotations(document)[0].Movie!;
                return (read.File is not null) == (movie && file)
                    && read.Rotation == (movie && shape ? turns : 0)
                    && read.Aspect.Length == (movie && shape ? AspectValues : 0)
                    && read.HasPoster == (movie && poster is PosterEntry.Yes or PosterEntry.Number);
            },
            iter: Samples);

    /// <summary>Determines whether a list read ends as cancelled.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="pending">The read.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static async Task<bool> IsCancelled<T>(ValueTask<IReadOnlyList<T>> pending)
    {
        try
        {
            _ = await pending;
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }

    /// <summary>Reads links with the blocking reader.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The links.</returns>
    private static IReadOnlyList<PdfLink> Links(PdfDocument document) => PdfDocumentLinks.GetLinks(document, 0);

    /// <summary>Reads the outline with the blocking reader.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The entries.</returns>
    private static IReadOnlyList<PdfOutlineItem> Outline(PdfDocument document) => PdfDocumentNavigation.GetOutline(document);

    /// <summary>Writes an annotation.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <returns>The object body.</returns>
    private static string Write(Annotation annotation)
    {
        var action = annotation.Action switch
        {
            ActionEntry.GoTo => " /A << /S /GoTo /D [3 0 R /Fit] >>",
            ActionEntry.EmptyGoTo => " /A << /S /GoTo >>",
            ActionEntry.BrokenGoTo => " /A << /S /GoTo /D 90 0 R >>",
            ActionEntry.Uri => " /A << /S /URI /URI (https://example.invalid/) >>",
            ActionEntry.Script => " /A << /S /JavaScript /JS (x) >>",
            ActionEntry.ResetForm => " /A << /S /ResetForm >>",
            ActionEntry.MissingScript => " /A << /S /JavaScript >>",
            ActionEntry.Unknown => " /A << /S /Unsupported >>",
            _ => string.Empty,
        };
        var destination = annotation.Destination switch
        {
            DestinationEntry.Page => " /Dest [3 0 R /Fit]",
            DestinationEntry.Missing => " /Dest 90 0 R",
            DestinationEntry.UnknownName => " /Dest /Nowhere",
            _ => string.Empty,
        };
        var subtype = annotation.Link ? "Link" : "Text";
        var rectangle = annotation.Placed ? " /Rect [0 0 1 1]" : string.Empty;
        return $"<< /Type /Annot /Subtype /{subtype}{rectangle}{action}{destination} >>";
    }

    /// <summary>Determines whether an annotation makes a link.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool Leads(Annotation annotation) =>
        annotation is { Link: true, Placed: true }
        && (annotation.Destination == DestinationEntry.Page
            || annotation.Action is ActionEntry.GoTo or ActionEntry.Uri or ActionEntry.Script or ActionEntry.ResetForm);

    /// <summary>Builds a file with an outline of the entries.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="outlined">Whether the catalog names the outline.</param>
    /// <returns>The file.</returns>
    private static byte[] OutlineFile(Entry[] entries, bool outlined)
    {
        var outlines = outlined ? " /Outlines 4 0 R" : string.Empty;
        var first = entries.Length == 0 ? string.Empty : "/First 5 0 R";
        List<string> objects = [$"<< /Type /Catalog /Pages 2 0 R{outlines} >>", PageTree, OnePage[2], $"<< {first} >>"];
        for (var i = 0; i < entries.Length; i++)
        {
            var title = entries[i].Titled ? string.Create(CultureInfo.InvariantCulture, $" /Title (entry {i})") : string.Empty;
            var next = i + 1 < entries.Length ? string.Create(CultureInfo.InvariantCulture, $" /Next {FirstEntry + i + 1} 0 R") : string.Empty;
            objects.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Parent 4 0 R /Count {entries[i].Count}{title}{next} >>"));
        }

        return MiniPdf.Build([.. objects]);
    }

    /// <summary>A generated annotation.</summary>
    /// <param name="Action">Its action.</param>
    /// <param name="Destination">Its destination.</param>
    /// <param name="Link">Whether it is a link.</param>
    /// <param name="Placed">Whether it has a rectangle.</param>
    private sealed record Annotation(ActionEntry Action, DestinationEntry Destination, bool Link, bool Placed);

    /// <summary>A generated outline entry.</summary>
    /// <param name="Titled">Whether it has a title.</param>
    /// <param name="Count">Its count of visible descendants.</param>
    private sealed record Entry(bool Titled, int Count);
}
