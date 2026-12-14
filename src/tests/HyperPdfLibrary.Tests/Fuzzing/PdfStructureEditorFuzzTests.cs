// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Edits structure trees of every shape, including ones a conforming writer never makes.</summary>
public sealed class PdfStructureEditorFuzzTests
{
    /// <summary>The number of generated trees.</summary>
    private const int Samples = 6000;

    /// <summary>The number of lifts tried.</summary>
    private const int Lifts = 300;

    /// <summary>The most elements a tree holds.</summary>
    private const int Elements = 6;

    /// <summary>The most edits made to one tree.</summary>
    private const int Edits = 4;

    /// <summary>The number of the first element object.</summary>
    private const int FirstElement = 8;

    /// <summary>The object number of the structure tree root.</summary>
    private const int TreeRoot = 5;

    /// <summary>The most tags a tree of this size can flatten to.</summary>
    private const int MostTags = Elements * 2;

    /// <summary>The largest move.</summary>
    private const int LargestMove = 3;

    /// <summary>The children a tag has once another joins its only one.</summary>
    private const int MovedKids = 2;

    /// <summary>The type a table holds only once.</summary>
    private const string CaptionType = "Caption";

    /// <summary>The edits tried on a lone child.</summary>
    private const int LoneEdits = 3;

    /// <summary>A length past every standard type name.</summary>
    private const int ShortestLongName = 100;

    /// <summary>The values of the text field enumeration, and one past them.</summary>
    private const int TextFields = 6;

    /// <summary>The structure types a tree is made of.</summary>
    private static readonly string[] Types =
    [
        "Document", "Part", "Sect", "P", "H1", "H2", "Table", "TR", "TD", "THead", "Caption", "L", "LI", "Lbl", "LBody",
        "Title", "Span", "TOC", "TOCI", "Ruby", "RB", "FENote", "Figure", "Nonsense",
        "ALongNameThatNoStandardTypeCouldEverHave",
    ];

    /// <summary>The text written into a text entry.</summary>
    private static readonly string?[] Texts = [null, string.Empty, "en-AU", "not a language!", "Some text"];

    /// <summary>The edit made.</summary>
    private enum Operation
    {
        /// <summary>Changes a tag's type.</summary>
        SetType = 0,

        /// <summary>Changes a text entry.</summary>
        SetText = 1,

        /// <summary>Moves a tag among its siblings.</summary>
        Move = 2,

        /// <summary>Removes a tag.</summary>
        Remove = 3,

        /// <summary>Moves a tag into the one above it.</summary>
        Nest = 4,

        /// <summary>Moves a tag out of its parent.</summary>
        Unnest = 5,

        /// <summary>Moves a tag into another.</summary>
        MoveInto = 6,

        /// <summary>Lists the types a tag may take.</summary>
        Choices = 7,
    }

    /// <summary>What a tag holds besides its child tags.</summary>
    private enum Held
    {
        /// <summary>Child tags only.</summary>
        Nothing = 0,

        /// <summary>A marked content number.</summary>
        Marked = 1,

        /// <summary>An annotation.</summary>
        Annotation = 2,
    }

    /// <summary>The namespace a tag names.</summary>
    private enum Space
    {
        /// <summary>None, so the file's version decides.</summary>
        Implied = 0,

        /// <summary>The PDF 2.0 namespace.</summary>
        Current = 1,

        /// <summary>The PDF 1.7 namespace.</summary>
        Older = 2,
    }

    /// <summary>Gets a type, leaning towards the tags a parent may hold only once.</summary>
    private static Gen<int> TypeNumber =>
        Gen.OneOf(Gen.Int[0, Types.Length - 1], Gen.Int[Array.IndexOf(Types, "Table"), Array.IndexOf(Types, "Caption")]);

    /// <summary>Gets one element of a tree.</summary>
    private static Gen<Node> Element =>
        Gen.Select(TypeNumber, Gen.Int[0, Elements], Gen.Select(Gen.Bool, Gen.Bool), Gen.Enum<Space>(), Gen.Enum<Held>())
            .Select(static (type, parent, flags, space, held) => new Node(type, parent, flags.Item1, flags.Item2, space, held));

    /// <summary>Gets one edit.</summary>
    private static Gen<Edit> Change =>
        Gen.Select(Gen.Enum<Operation>(), Gen.Select(Gen.Int[0, MostTags], Gen.Int[0, MostTags]), TypeNumber, Gen.Int[-LargestMove, LargestMove], Gen.Bool)
            .Select(static (operation, tags, type, offset, stale) => new Edit(operation, tags.Item1, tags.Item2, type, offset, stale));

    /// <summary>Every edit either leaves a readable tree or is refused with a plain reason.</summary>
    [Test]
    public void EditsKeepTheTreeReadable() =>
        Gen.Select(Element.Array[1, Elements], Change.Array[1, Edits], Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool)).Sample(
            static (nodes, edits, shape) =>
            {
                using var document = PdfDocumentReader.Open(Build(nodes, new(shape.Item1, shape.Item2, shape.Item3)), null);
                var first = Flatten(document);
                foreach (var edit in edits)
                {
                    // Some edits use tags read before earlier edits, as a caller with an old tree would.
                    var all = edit.Stale ? first : Flatten(document);
                    if (all.Count == 0)
                    {
                        return true;
                    }

                    Attempt(document, all[edit.Target % all.Count], all[edit.Other % all.Count], edit);
                }

                return Flatten(document).Count <= MostTags;
            },
            iter: Samples);

    /// <summary>A tag of a type no list names is lifted when the tag holding it is removed.</summary>
    [Test]
    public void UnknownTagsAreLifted() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.OneOf(Gen.Const("Part"), Gen.Const("Sect")),
            Gen.OneOf(Gen.Const("Nonsense"), Gen.Const("ALongNameThatNoStandardTypeCouldEverHave")),
            Gen.Const(shape.Pick(Enum.GetValues<Held>())),
            Gen.Const(shape.Flag()))).Sample(
            static (outer, inner, held, current) =>
            {
                Node[] nodes =
                [
                    new(Array.IndexOf(Types, outer), 0, false, false, Space.Implied, Held.Nothing),
                    new(Array.IndexOf(Types, inner), 1, false, false, Space.Implied, held),
                ];
                using var document = PdfDocumentReader.Open(Build(nodes, new(false, current, false)), null);
                PdfDocumentStructureEditing.Remove(document, Flatten(document)[0]);
                return Flatten(document) is [var lifted] && lifted.RawType == inner;
            },
            iter: Lifts);

    /// <summary>
    /// A tag read from an earlier state of a document, which may no longer sit where it did, is refused or changed, and the
    /// tree stays readable.
    /// </summary>
    [Test]
    public void TagsFromAnEarlierTreeAreRefusedOrApplied() =>
        Gen.Select(Element.Array[1, Elements], Element.Array[1, Elements], Change.Array[1, Edits], Gen.Bool).Sample(
            static (before, after, edits, current) =>
            {
                using var old = PdfDocumentReader.Open(Build(before, new(false, current, false)), null);
                using var document = PdfDocumentReader.Open(Build(after, new(false, current, false)), null);
                var stale = Flatten(old);
                foreach (var edit in edits)
                {
                    if (stale.Count == 0)
                    {
                        break;
                    }

                    Attempt(document, stale[edit.Target % stale.Count], stale[edit.Other % stale.Count], edit);
                }

                return Flatten(document).Count <= MostTags;
            },
            iter: Samples);

    /// <summary>A type name too long to be standard is refused; a standard one is written.</summary>
    [Test]
    public void TypeNamesPastAnyStandardOneAreRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Int[ShortestLongName, ShortestLongName * ShortestLongName], Gen.Bool)).Sample(
            static (tooLong, length, current) =>
            {
                using var document = PdfDocumentReader.Open(Build([Leaf("P", 0)], new(false, current, false)), null);
                var type = tooLong ? new string('P', length) : "Div";
                try
                {
                    PdfDocumentStructureEditing.SetType(document, Flatten(document)[0], type);
                }
                catch (ArgumentException)
                {
                    return tooLong;
                }

                return !tooLong && Flatten(document)[0].RawType == type;
            });

    /// <summary>Every text entry is written, and a value past the last is refused.</summary>
    [Test]
    public void EveryTextEntryIsWrittenOrRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Range(0, TextFields - 1)), Gen.Bool)).Sample(
            static (field, current) =>
            {
                using var document = PdfDocumentReader.Open(Build([Leaf("P", 0)], new(false, current, false)), null);
                try
                {
                    PdfDocumentStructureEditing.SetText(document, Flatten(document)[0], (PdfStructureTextField)field, "en-AU");
                }
                catch (ArgumentException)
                {
                    return field == TextFields - 1;
                }

                return field < TextFields - 1;
            });

    /// <summary>A tag whose child is written inside it cannot be removed; a child of its own is lifted.</summary>
    [Test]
    public void OnlyAChildOfItsOwnIsLifted() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Enum<Held>(), Gen.Bool)).Sample(
            static (direct, held, current) =>
            {
                Node[] nodes = [Leaf("Sect", 0), Leaf("P", 1) with { Direct = direct, Held = held }];
                using var document = PdfDocumentReader.Open(Build(nodes, new(false, current, false)), null);
                try
                {
                    PdfDocumentStructureEditing.Remove(document, Flatten(document)[0]);
                }
                catch (InvalidOperationException)
                {
                    return direct;
                }

                return !direct && Flatten(document) is [{ RawType: "P" }];
            });

    /// <summary>A table takes a caption unless it already has one.</summary>
    [Test]
    public void ATableTakesOneCaption() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Enum<Held>(), Gen.Bool)).Sample(
            static (captioned, held, current) =>
            {
                Node[] nodes = [Leaf("Table", 0), Leaf(captioned ? CaptionType : "TR", 1), Leaf(CaptionType, 0) with { Held = held }];
                using var document = PdfDocumentReader.Open(Build(nodes, new(false, current, false)), null);
                var tags = Flatten(document);
                try
                {
                    PdfDocumentStructureEditing.MoveInto(document, tags[1], tags[0]);
                }
                catch (InvalidOperationException)
                {
                    return captioned && current;
                }

                // Only a PDF 2.0 file applies the containment rules to a tag that names no namespace.
                return !(captioned && current);
            });

    /// <summary>A tag moved into one whose only child is written without an array joins that child.</summary>
    [Test]
    public void MovingIntoALoneChildKeepsIt() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Bool)).Sample(
            static (direct, current) =>
            {
                Node[] nodes = [Leaf("Sect", 0), Leaf("P", 1) with { Direct = direct }, Leaf("P", 0)];
                using var document = PdfDocumentReader.Open(Build(nodes, new(false, current, false)), null);
                var tags = Flatten(document);
                PdfDocumentStructureEditing.MoveInto(document, tags[1], tags[0]);
                return Flatten(document) is [{ Kids.Count: MovedKids }, _, _];
            });

    /// <summary>A tag that is its parent's only child, of a standard type or not, stays, is removed or moves out of it.</summary>
    [Test]
    public void ALoneChildStaysOrLeaves() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Range(0, LoneEdits - 1)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Bool)).Sample(
            static (edit, direct, unknown, current) =>
            {
                Node[] nodes = [Leaf("Sect", 0), Leaf(unknown ? "Nonsense" : "P", 1) with { Direct = direct }, Leaf("Part", 0)];
                using var document = PdfDocumentReader.Open(Build(nodes, new(false, current, false)), null);
                var tags = Flatten(document);
                try
                {
                    switch (edit)
                    {
                        case 0:
                        {
                            return !PdfDocumentStructureEditing.Move(document, tags[^1], 1);
                        }

                        case 1:
                        {
                            PdfDocumentStructureEditing.Remove(document, tags[^1]);
                            break;
                        }

                        default:
                        {
                            PdfDocumentStructureEditing.MoveInto(document, tags[^1], tags[1]);
                            break;
                        }
                    }
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException)
                {
                    // The rules refuse the change.
                }

                return Flatten(document).Count >= nodes.Length - 1;
            });

    /// <summary>A tag from an earlier tree whose parent now holds only another tag is refused.</summary>
    [Test]
    public void ATagItsParentNoLongerHoldsIsRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Enum<Held>())).Sample(
            static (current, held) =>
            {
                using var old = PdfDocumentReader.Open(Build([Leaf("Sect", 0), Leaf("P", 1)], new(false, current, false)), null);
                Node[] now = [Leaf("Sect", 0), Leaf("Part", 0), Leaf("P", 1) with { Held = held }];
                using var document = PdfDocumentReader.Open(Build(now, new(false, current, false)), null);
                try
                {
                    PdfDocumentStructureEditing.Remove(document, Flatten(old)[^1]);
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            });

    /// <summary>Makes an element with nothing of its own.</summary>
    /// <param name="type">Its type.</param>
    /// <param name="parent">Which earlier element holds it.</param>
    /// <returns>The element.</returns>
    private static Node Leaf(string type, int parent) => new(Array.IndexOf(Types, type), parent, false, false, Space.Implied, Held.Nothing);

    /// <summary>Applies one edit, which the rules or the tag may refuse.</summary>
    /// <param name="document">The document.</param>
    /// <param name="target">The tag.</param>
    /// <param name="other">The other tag.</param>
    /// <param name="edit">The edit.</param>
    private static void Attempt(PdfDocument document, PdfStructureElement target, PdfStructureElement other, Edit edit)
    {
        try
        {
            Apply(document, target, other, edit);
        }
        catch (InvalidOperationException)
        {
            // The rules refuse the change.
        }
        catch (ArgumentException)
        {
            // The tag or the value cannot be used here.
        }
    }

    /// <summary>Makes one edit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="target">The tag to change.</param>
    /// <param name="other">Another tag.</param>
    /// <param name="edit">The edit.</param>
    private static void Apply(PdfDocument document, PdfStructureElement target, PdfStructureElement other, Edit edit)
    {
        switch (edit.Operation)
        {
            case Operation.SetType:
            {
                PdfDocumentStructureEditing.SetType(document, target, Types[edit.Type]);
                break;
            }

            case Operation.SetText:
            {
                var field = (PdfStructureTextField)(edit.Type % TextFields);
                PdfDocumentStructureEditing.SetText(document, target, field, Texts[edit.Other % Texts.Length]);
                break;
            }

            case Operation.Move:
            {
                _ = PdfDocumentStructureEditing.Move(document, target, edit.Offset);
                break;
            }

            case Operation.Remove:
            {
                PdfDocumentStructureEditing.Remove(document, target);
                break;
            }

            case Operation.Nest:
            {
                PdfDocumentStructureEditing.Nest(document, target);
                break;
            }

            case Operation.Unnest:
            {
                PdfDocumentStructureEditing.Unnest(document, target);
                break;
            }

            case Operation.MoveInto:
            {
                PdfDocumentStructureEditing.MoveInto(document, target, other);
                break;
            }

            default:
            {
                _ = PdfDocumentStructureEditing.GetTypeChoices(document, target);
                break;
            }
        }
    }

    /// <summary>Lists every tag of a document.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The tags.</returns>
    private static List<PdfStructureElement> Flatten(PdfDocument document)
    {
        var all = new List<PdfStructureElement>();
        if (PdfDocumentTagged.GetStructureTree(document) is not { } tree)
        {
            return all;
        }

        all.AddRange(tree.Roots);
        for (var i = 0; i < all.Count; i++)
        {
            foreach (var kid in all[i].Kids)
            {
                if (kid.Element is { } child)
                {
                    all.Add(child);
                }
            }
        }

        return all;
    }

    /// <summary>Writes a tree into a file.</summary>
    /// <param name="nodes">The elements; each one's parent is an earlier element or the tree root.</param>
    /// <param name="shape">How the root's children, the root and the version are written.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Node[] nodes, Shape shape)
    {
        var kids = new StringBuilder[nodes.Length + 1];
        for (var i = 0; i < kids.Length; i++)
        {
            kids[i] = new();
        }

        var bodies = new string[nodes.Length];
        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            var node = nodes[i];
            var parent = node.Parent % (i + 1);
            var body = Body(node, parent == 0 ? TreeRoot : FirstElement + parent - 1, kids[i + 1].ToString());
            bodies[i] = body;
            var listed = node.Direct ? body : string.Create(CultureInfo.InvariantCulture, $"{FirstElement + i} 0 R");
            _ = kids[parent].Insert(0, $"{listed} ");
        }

        var rootKids = shape.BareKid && nodes.Length == 1 ? kids[0].ToString() : $"[{kids[0]}]";
        var root = $"<< /Type /StructTreeRoot /K {rootKids} >>";
        var file = MiniPdf.Build(
        [
            $"<< /Type /Catalog /Pages 2 0 R /StructTreeRoot {(shape.InlineRoot ? root : "5 0 R")} >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>",
            root,
            "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>",
            "<< /Type /Namespace /NS (http://iso.org/pdf/ssn) >>",
            .. bodies,
        ]);

        // The header says which version the file is.
        file["%PDF-"u8.Length] = shape.Current ? (byte)'2' : (byte)'1';
        return file;
    }

    /// <summary>Writes one element's dictionary.</summary>
    /// <param name="node">The element.</param>
    /// <param name="parent">Its parent's object number.</param>
    /// <param name="children">Its child elements.</param>
    /// <returns>The dictionary.</returns>
    private static string Body(Node node, int parent, string children)
    {
        var space = node.Space switch
        {
            Space.Current => "/NS 6 0 R",
            Space.Older => "/NS 7 0 R",
            _ => string.Empty,
        };
        var id = node.Identified ? "/ID (tag)" : string.Empty;
        var marked = node.Held switch
        {
            Held.Marked => "0",
            Held.Annotation => "<< /Type /OBJR /Obj 4 0 R /Pg 3 0 R >>",
            _ => string.Empty,
        };

        // A lone child is written without an array.
        var lone = marked.Length == 0 && !children.Contains('<', StringComparison.Ordinal) && children.IndexOf('R', StringComparison.Ordinal) == children.LastIndexOf('R');
        var content = lone && children.Length > 0 ? children : $"[{marked} {children}]";
        return $"<< /Type /StructElem /S /{Types[node.Type]} /P {parent} 0 R /Pg 3 0 R {space} {id} /K {content} >>";
    }

    /// <summary>One element of a generated tree.</summary>
    /// <param name="Type">Its type.</param>
    /// <param name="Parent">Which earlier element holds it.</param>
    /// <param name="Direct">Whether it is written inside its parent.</param>
    /// <param name="Identified">Whether it has an ID.</param>
    /// <param name="Space">The namespace it names.</param>
    /// <param name="Held">What it holds.</param>
    private sealed record Node(int Type, int Parent, bool Direct, bool Identified, Space Space, Held Held);

    /// <summary>How the tree root is written.</summary>
    /// <param name="BareKid">Whether a lone child is written without an array.</param>
    /// <param name="Current">Whether the file says it is PDF 2.0.</param>
    /// <param name="InlineRoot">Whether the root is written inside the catalog.</param>
    private sealed record Shape(bool BareKid, bool Current, bool InlineRoot);

    /// <summary>One edit.</summary>
    /// <param name="Operation">What to do.</param>
    /// <param name="Target">The tag to change.</param>
    /// <param name="Other">Another tag, or the text to write.</param>
    /// <param name="Type">The type or text field to set.</param>
    /// <param name="Offset">How far to move.</param>
    /// <param name="Stale">Whether the tags come from the tree as first read.</param>
    private sealed record Edit(Operation Operation, int Target, int Other, int Type, int Offset, bool Stale);
}
