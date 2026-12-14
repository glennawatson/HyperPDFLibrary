// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Changes layers of files whose optional content properties are laid out in every way.</summary>
public sealed class PdfLayerEditorFuzzTests
{
    /// <summary>The number of generated files.</summary>
    private const int Samples = 20_000;

    /// <summary>The most edits made to one file.</summary>
    private const int Edits = 4;

    /// <summary>The object number of the first layer.</summary>
    private const int FirstLayer = 4;

    /// <summary>The object number of the second layer.</summary>
    private const int SecondLayer = 5;

    /// <summary>The object number of the third layer.</summary>
    private const int ThirdLayer = 6;

    /// <summary>A reference to the first layer.</summary>
    private const string FirstReference = "4 0 R";

    /// <summary>A reference to the second layer.</summary>
    private const string SecondReference = "5 0 R";

    /// <summary>The variant that sets a print state.</summary>
    private const int PrintVariant = 2;

    /// <summary>The most entries of a configuration array.</summary>
    private const int Entries = 4;

    /// <summary>A depth past the deepest order the editor follows.</summary>
    private const int TooDeep = 70;

    /// <summary>The object number of the first layer of a claimed file.</summary>
    private const int ClaimedFirst = 5;

    /// <summary>The number of orders tried.</summary>
    private const int Orders = 600;

    /// <summary>A PDF/A-2B claim.</summary>
    private const string Claim = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
        + "<rdf:Description xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='2' pdfaid:conformance='B'/></rdf:RDF></x:xmpmeta>";

    /// <summary>A tree of one page.</summary>
    private const string PageTree = "<< /Type /Pages /Count 1 /Kids [3 0 R] >>";

    /// <summary>A page with nothing on it.</summary>
    private const string BlankPage = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>";

    /// <summary>A second layer.</summary>
    private const string SecondOcg = "<< /Type /OCG /Name (Two) >>";

    /// <summary>The pieces an order, a group list or a state list is made of.</summary>
    private static readonly string[] Pieces =
    [
        "4 0 R", "5 0 R", "6 0 R", "[5 0 R]", "[(Label) 5 0 R]", "[[4 0 R] 6 0 R]", "[]", "(Label)", "7", "[4 0 R 5 0 R]",
        "<< /Event /View /Category [/View] /OCGs [4 0 R 5 0 R] >>", "<< /Event /View >>", "8 0 R", "9 0 R",
    ];

    /// <summary>The edit made.</summary>
    private enum Operation
    {
        /// <summary>Adds a layer.</summary>
        Add = 0,

        /// <summary>Removes a layer.</summary>
        Remove = 1,

        /// <summary>Renames a layer.</summary>
        Rename = 2,

        /// <summary>Shows or hides a layer.</summary>
        Visible = 3,

        /// <summary>Locks or unlocks a layer.</summary>
        Locked = 4,

        /// <summary>Sets how a layer is used.</summary>
        Usage = 5,

        /// <summary>Sets the listing order.</summary>
        Order = 6,

        /// <summary>Sets the radio groups.</summary>
        Groups = 7,
    }

    /// <summary>Gets a list of pieces, or an absent entry.</summary>
    private static Gen<string?> List =>
        Gen.OneOf(Absent, Gen.Int[0, Pieces.Length - 1].Array[0, Entries].Select(static at => (string?)$"[{string.Join(' ', Array.ConvertAll(at, static i => Pieces[i]))}]"));

    /// <summary>Gets an absent value.</summary>
    private static Gen<string?> Absent => Gen.Const(static () => (string?)null);

    /// <summary>Gets a configuration dictionary.</summary>
    private static Gen<string> Configuration =>
        Gen.Select(Gen.Select(List, List, List), Gen.Select(List, List, List), Gen.Bool)
            .Select(static (states, others, baseOff) => Write(new(states.Item1, states.Item2, states.Item3, others.Item1, others.Item2, others.Item3, baseOff)));

    /// <summary>Gets one edit.</summary>
    private static Gen<Edit> Change =>
        Gen.Select(Gen.Enum<Operation>(), Gen.Int[0, Edits], Gen.Int[0, Edits], Gen.Bool, Gen.Int[0, Entries])
            .Select(static (operation, layer, other, flag, variant) => new Edit(operation, layer, other, flag, variant));

    /// <summary>Every edit either works or is refused, and the layers can still be read.</summary>
    [Test]
    public void LayerEditsLeaveReadableLayers() =>
        Gen.Select(Gen.OneOf(Absent, Configuration.Select(static c => (string?)c)), Configuration, Gen.Bool, Change.Array[1, Edits]).Sample(
            static (defaults, alternate, hasProperties, edits) =>
            {
                using var document = PdfDocumentReader.Open(Build(defaults, alternate, hasProperties), null);
                foreach (var edit in edits)
                {
                    try
                    {
                        Apply(document, edit);
                    }
                    catch (ArgumentException)
                    {
                        // The layer or the value cannot be used.
                    }
                    catch (InvalidOperationException)
                    {
                        // The document forbids the change.
                    }
                }

                return PdfDocumentLayers.GetOptionalContent(document) is not null;
            },
            iter: Samples);

    /// <summary>A file that claims PDF/A keeps every layer listed; one without a claim may list any of them.</summary>
    [Test]
    public void APdfAOrderMustListEveryLayer() =>
        Gen.Select(Gen.Int[1, Entries], Gen.UInt, Gen.Bool, Gen.Bool).Sample(
            static (count, mask, claimed, nested) =>
            {
                var references = string.Join(' ', Enumerable.Range(ClaimedFirst, count).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
                var metadata = claimed ? "/Metadata 4 0 R" : string.Empty;
                var file = MiniPdf.Build(
                [
                    $"<< /Type /Catalog /Pages 2 0 R {metadata} /OCProperties << /OCGs [{references}] /D << >> >> >>",
                    PageTree,
                    BlankPage,
                    MiniPdf.Stream("/Type /Metadata /Subtype /XML", Claim),
                    .. Enumerable.Repeat("<< /Type /OCG /Name (L) >>", count),
                ]);
                using var document = PdfDocumentReader.Open(file, null);
                var listed = Enumerable.Range(0, count).Where(i => (mask & (1U << i)) != 0).Select(static i => new PdfLayerNode("L", ClaimedFirst + i, [])).ToList();
                PdfLayerNode[] order = nested && listed.Count > 1 ? [listed[0] with { Children = [.. listed.Skip(1)] }] : [.. listed];
                var allowed = !claimed || listed.Count == count;
                try
                {
                    PdfDocumentLayerEditing.SetLayerOrder(document, order);
                    return allowed;
                }
                catch (ArgumentException)
                {
                    return !allowed;
                }
            },
            iter: Orders);

    /// <summary>A new radio group keeps the first of its layers that starts on, and none when none does.</summary>
    [Test]
    public void RadioGroupsKeepTheFirstLayerThatStartsOn() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Char['a', 'z'].Array[1, Edits])).Sample(
            static (first, second, baseOff, name) =>
            {
                var off = $"{(first ? string.Empty : FirstReference)} {(second ? string.Empty : SecondReference)}";
                var on = $"{(first ? FirstReference : string.Empty)} {(second ? SecondReference : string.Empty)}";
                var states = baseOff ? $"/BaseState /OFF /ON [{on}]" : $"/OFF [{off}]";
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build(
                        $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R 5 0 R] /D << {states} >> >> >>",
                        PageTree,
                        BlankPage,
                        $"<< /Type /OCG /Name ({new string(name)}) >>",
                        SecondOcg),
                    null);
                PdfDocumentLayerEditing.SetRadioGroups(document, [[FirstLayer, SecondLayer]]);
                var content = PdfDocumentLayers.GetOptionalContent(document);
                return content.IsVisible(PdfValue.FromReference(new(FirstLayer, 0))) == first
                    && content.IsVisible(PdfValue.FromReference(new(SecondLayer, 0))) == (second && !first);
            });

    /// <summary>Removing a layer lifts the list of sublayers after it, and leaves a labelled list or another entry where it is.</summary>
    [Test]
    public void RemovingALayerLiftsOnlyItsSublayers() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("[5 0 R]", "[(Label) 5 0 R]", "[]", "7", string.Empty)),
            Gen.Const(shape.Flag()),
            Gen.Char['a', 'z'].Array[1, Edits])).Sample(static (after, last, name) =>
        {
            var order = last ? $"[5 0 R 4 0 R {after}]" : $"[4 0 R {after} 6 0 R]";
            using var document = PdfDocumentReader.Open(
                MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R 5 0 R 6 0 R] /D << /Order {order} /RBGroups [[4 0 R 5 0 R 6 0 R] [4 0 R 5 0 R]] >> >> >>",
                    PageTree,
                    BlankPage,
                    $"<< /Type /OCG /Name ({new string(name)}) >>",
                    SecondOcg,
                    "<< /Type /OCG /Name (Three) >>"),
                null);
            return PdfDocumentLayerEditing.RemoveLayer(document, FirstLayer) && PdfDocumentLayers.GetOptionalContent(document) is not null;
        });

    /// <summary>A layer is shown or hidden whatever the base state is, and removing it takes it out of the usage applications too.</summary>
    [Test]
    public void VisibilityAndRemovalReachEveryList() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Char['a', 'z'].Array[1, Edits])).Sample(static (baseOff, visible, applied, name) =>
        {
            var states = $"{(baseOff ? "/BaseState /OFF" : string.Empty)} /AS [7 << /Event /View /OCGs [{(applied ? FirstReference : string.Empty)} {SecondReference}] >>]";
            using var document = PdfDocumentReader.Open(
                MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R 5 0 R] /D << {states} >> >> >>",
                    PageTree,
                    BlankPage,
                    $"<< /Type /OCG /Name ({new string(name)}) >>",
                    SecondOcg),
                null);
            PdfDocumentLayerEditing.SetLayerVisible(document, FirstLayer, visible);
            var shown = PdfDocumentLayers.GetOptionalContent(document).IsVisible(PdfValue.FromReference(new(FirstLayer, 0)));
            var removed = PdfDocumentLayerEditing.RemoveLayer(document, FirstLayer);
            var configuration = document.Catalog.GetDictionary(KnownName.OCProperties)!.GetDictionary(KnownName.D)!;
            var listed = configuration.GetArray(KnownName.AS)!.GetDictionary(1)!.GetArray(KnownName.OCGs)!;
            return shown == visible && removed && listed.Count == 1 && listed.GetRaw(0).AsReference().Number == SecondLayer;
        });

    /// <summary>Writes a configuration dictionary.</summary>
    /// <param name="parts">Its entries.</param>
    /// <returns>The dictionary.</returns>
    private static string Write(Parts parts)
    {
        var states = $"{Entry("ON", parts.On)} {Entry("OFF", parts.Off)} {Entry("Locked", parts.Locked)} {(parts.BaseOff ? "/BaseState /OFF" : string.Empty)}";
        return $"<< {states} {Entry("Order", parts.Order)} {Entry("RBGroups", parts.Groups)} {Entry("AS", parts.States)} >>";
    }

    /// <summary>Writes one dictionary entry when it has a value.</summary>
    /// <param name="name">The entry's name.</param>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The entry.</returns>
    private static string Entry(string name, string? value) => value is null ? string.Empty : $"/{name} {value}";

    /// <summary>Builds a file with three layers.</summary>
    /// <param name="defaults">The default configuration, or <see langword="null"/>.</param>
    /// <param name="alternate">An alternate configuration.</param>
    /// <param name="hasProperties">Whether the catalog has optional content properties.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(string? defaults, string alternate, bool hasProperties)
    {
        var properties = hasProperties
            ? $"/OCProperties << /OCGs [4 0 R 5 0 R 6 0 R 3] {Entry("D", defaults)} /Configs [{alternate} 8 0 R 9 0 R 7] >>"
            : string.Empty;
        return MiniPdf.Build(
            $"<< /Type /Catalog /Pages 2 0 R {properties} >>",
            PageTree,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Properties << /L 6 0 R >> >> /Contents 7 0 R >>",
            "<< /Type /OCG /Name (One) >>",
            SecondOcg,
            "<< /Type /OCG /Name (Three) >>",
            MiniPdf.Stream(string.Empty, "/OC /L BDC EMC"),
            alternate);
    }

    /// <summary>Makes one edit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="edit">The edit.</param>
    private static void Apply(PdfDocument document, Edit edit)
    {
        var layer = FirstLayer + edit.Layer;
        var other = FirstLayer + edit.Other;
        switch (edit.Operation)
        {
            case Operation.Add:
            {
                var spec = new PdfLayerSpec(edit.Variant == 0 ? " " : "New") { IsVisible = edit.Flag, IsLocked = edit.Other == 0, Usage = UsageFor(edit) };
                _ = PdfDocumentLayerEditing.AddLayer(document, spec with { Intent = IntentFor(edit) });
                break;
            }

            case Operation.Remove:
            {
                _ = PdfDocumentLayerEditing.RemoveLayer(document, layer);
                break;
            }

            case Operation.Rename:
            {
                PdfDocumentLayerEditing.RenameLayer(document, layer, "Renamed");
                break;
            }

            case Operation.Visible:
            {
                PdfDocumentLayerEditing.SetLayerVisible(document, layer, edit.Flag);
                break;
            }

            case Operation.Locked:
            {
                PdfDocumentLayerEditing.SetLayerLocked(document, layer, edit.Flag);
                break;
            }

            case Operation.Usage:
            {
                PdfDocumentLayerEditing.SetLayerUsage(document, layer, UsageFor(edit));
                break;
            }

            case Operation.Order:
            {
                PdfDocumentLayerEditing.SetLayerOrder(document, OrderFor(edit, layer, other));
                break;
            }

            default:
            {
                int[][] groups = edit.Variant switch
                {
                    0 => [],
                    1 => [[layer]],
                    _ => [[layer, other], [FirstLayer, SecondLayer]],
                };
                PdfDocumentLayerEditing.SetRadioGroups(document, groups);
                break;
            }
        }
    }

    /// <summary>Gets a usage.</summary>
    /// <param name="edit">The edit.</param>
    /// <returns>The usage, or <see langword="null"/>.</returns>
    private static PdfLayerUsage? UsageFor(Edit edit) =>
        edit.Variant switch
        {
            0 => null,
            1 => new() { ViewState = edit.Flag, Creator = "App" },
            PrintVariant => new() { PrintState = edit.Flag, Creator = "App", CreatorSubtype = "Artwork" },
            _ => new() { ExportState = edit.Flag },
        };

    /// <summary>Gets a listing order.</summary>
    /// <param name="edit">The edit.</param>
    /// <param name="layer">A layer.</param>
    /// <param name="other">Another layer.</param>
    /// <returns>The order.</returns>
    private static PdfLayerNode[] OrderFor(Edit edit, int layer, int other)
    {
        PdfLayerNode child = new("Child", other, []);
        if (edit.Variant == 0)
        {
            var deep = child;
            for (var i = 0; i < TooDeep; i++)
            {
                deep = new("Label", 0, [deep]);
            }

            return [deep];
        }

        return edit.Flag ? [new("Label", 0, [new("Layer", layer, [child])])] : [new("Layer", layer, []), child, new("Rest", ThirdLayer, [])];
    }

    /// <summary>Gets an intent.</summary>
    /// <param name="edit">The edit.</param>
    /// <returns>The intent.</returns>
    private static string IntentFor(Edit edit) =>
        edit.Variant switch
        {
            1 => "Nope",
            0 => "View",
            _ => "Design",
        };

    /// <summary>The entries of a configuration; each is left out when <see langword="null"/>.</summary>
    /// <param name="On">The layers on.</param>
    /// <param name="Off">The layers off.</param>
    /// <param name="Locked">The locked layers.</param>
    /// <param name="Order">The listing order.</param>
    /// <param name="Groups">The radio groups.</param>
    /// <param name="States">The usage application dictionaries.</param>
    /// <param name="BaseOff">Whether layers start off.</param>
    private sealed record Parts(string? On, string? Off, string? Locked, string? Order, string? Groups, string? States, bool BaseOff);

    /// <summary>One edit.</summary>
    /// <param name="Operation">What to do.</param>
    /// <param name="Layer">The layer, counted from the first.</param>
    /// <param name="Other">Another layer.</param>
    /// <param name="Flag">A switch.</param>
    /// <param name="Variant">Which form of the value to give.</param>
    private sealed record Edit(Operation Operation, int Layer, int Other, bool Flag, int Variant);
}
