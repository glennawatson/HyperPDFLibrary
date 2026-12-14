// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that any layout tree turns into well nested elements that claim each unit at most once.</summary>
public sealed class TagBlocksFuzzTests
{
    /// <summary>The number of generated layouts to convert.</summary>
    private const int Samples = 2000;

    /// <summary>The number of units on a page.</summary>
    private const int Units = 8;

    /// <summary>The most nodes in one layout.</summary>
    private const int MostNodes = 24;

    /// <summary>The height of a generated node.</summary>
    private const float Height = 10;

    /// <summary>A position well below another node.</summary>
    private const int Below = 5;

    /// <summary>The roles generated.</summary>
    private static readonly PdfSemanticRole[] Roles = Enum.GetValues<PdfSemanticRole>();

    /// <summary>Elements nest inside the list, and every owned unit is owned once.</summary>
    [Test]
    public void AnyLayoutBecomesNestedElements()
    {
        var node = Gen.Select(Gen.OneOf(Roles), Gen.Int[0, MostNodes], Gen.Int[-1, Units], Gen.Int[0, Units], Gen.Bool)
            .Select(static (role, parent, item, position, described) => new Shape(role, parent, item, position, described));
        Gen.Select(node.Array[1, MostNodes], Gen.Int[0, (1 << Units) - 1], Gen.Bool, Gen.Bool).Sample(
            Convert,
            iter: Samples);
    }

    /// <summary>A caption with content sits before a figure when it is above it, and after it otherwise.</summary>
    [Test]
    public void CaptionsSitBesideTheirFigure() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (above, hasText) =>
            {
                Shape[] shapes =
                [
                    new(PdfSemanticRole.Figure, int.MaxValue, 0, 1, false),
                    new(PdfSemanticRole.Caption, 0, hasText ? 1 : -1, above ? 0 : Below, false),
                ];
                var units = new TagUnit[] { new(0, 1, TagUnitKind.Figure), new(1, 1 + 1, TagUnitKind.Text) };
                PdfMarkedGlyph[] glyphs = [new(default, 0, false, 0, 0, Height), new(default, 1, false, 0, 0, Height)];
                var content = new PdfMarkedContentPage(0, string.Empty, glyphs, McidGraphics.Empty, false, new([], [], Height, Height), new(0, 0));
                var build = new TagBuild(content, units, [-1, -1], []);
                TagBlocks.Build(new(0, PdfNodeOrigin.Inferred, Tree(shapes), content), ref build, false);
                var figureFirst = build.Nodes[0].IsFigure;
                var made = build.NodeCount;
                build.Dispose();
                return made == (hasText ? 1 + 1 : 1) && figureFirst == !(above && hasText);
            },
            iter: Samples);

    /// <summary>Units count as all owned only when none is left.</summary>
    [Test]
    public void OwnershipIsCompleteOnlyWithoutGaps() =>
        Gen.Int[-1, 1].Array[0, Units].Sample(
            static owners => TagBlocks.AllOwned(owners) == Array.TrueForAll(owners, static owner => owner >= 0),
            iter: Samples);

    /// <summary>Builds the layout, converts it and checks the result.</summary>
    /// <param name="shapes">The nodes.</param>
    /// <param name="figures">The units that are images, as bits.</param>
    /// <param name="guess">Whether to carry guessed languages.</param>
    /// <param name="withContent">Whether the glyphs are known.</param>
    /// <returns><see langword="true"/> when the elements are well formed.</returns>
    private static bool Convert(Shape[] shapes, int figures, bool guess, bool withContent)
    {
        var content = withContent ? Page() : null;
        var page = new PdfSemanticPage(0, PdfNodeOrigin.Inferred, Tree(shapes), content);
        var units = new TagUnit[Units];
        for (var i = 0; i < Units; i++)
        {
            units[i] = new(i, i + 1, (figures & (1 << i)) != 0 ? TagUnitKind.Figure : TagUnitKind.Text);
        }

        var owners = new int[Units];
        Array.Fill(owners, -1);
        var build = new TagBuild(content, units, owners, []);
        TagBlocks.Build(page, ref build, guess);
        TagBlocks.AddUnclaimedFigures(ref build);
        var claimed = new HashSet<int>();
        var sound = true;
        for (var i = 0; i < build.NodeCount; i++)
        {
            var element = build.Nodes[i];
            sound &= element.Size >= 1 && i + element.Size <= build.NodeCount;
            for (var owned = 0; owned < element.UnitCount; owned++)
            {
                sound &= claimed.Add(build.OwnedUnits[element.UnitStart + owned]);
            }
        }

        build.Dispose();
        return sound;
    }

    /// <summary>Makes a page whose glyphs belong to each unit, and one that belongs to none.</summary>
    /// <returns>The page.</returns>
    private static PdfMarkedContentPage Page()
    {
        var glyphs = new PdfMarkedGlyph[Units];
        for (var i = 0; i < Units; i++)
        {
            glyphs[i] = new(default, Units - i - 1 - 1, false, 0, 0, Height);
        }

        return new(0, string.Empty, glyphs, McidGraphics.Empty, false, new([], [], Height, Height), new(0, 0));
    }

    /// <summary>Joins the generated nodes into trees: each hangs off an earlier node, or stands alone.</summary>
    /// <param name="shapes">The nodes.</param>
    /// <returns>The top level nodes.</returns>
    private static List<PdfSemanticNode> Tree(Shape[] shapes)
    {
        var made = new List<PdfSemanticNode>();
        var top = new List<PdfSemanticNode>();
        foreach (var shape in shapes)
        {
            var node = new PdfSemanticNode(shape.Role, PdfNodeOrigin.Inferred, 0)
            {
                Mcid = shape.Item,
                Level = 1,
                Bounds = new(0, shape.Position * Height, Height, (shape.Position * Height) + Height),
                InferredAlternateText = shape.Described ? "A picture" : null,
                InferredLanguage = "en",
            };
            node.SetItems(shape.Described ? [shape.Item, shape.Position] : [shape.Item]);
            if (shape.Parent < made.Count)
            {
                made[shape.Parent].Add(node);
            }
            else
            {
                top.Add(node);
            }

            made.Add(node);
        }

        return top;
    }

    /// <summary>One generated node.</summary>
    /// <param name="Role">The role.</param>
    /// <param name="Parent">The node it hangs from, when that node has been made.</param>
    /// <param name="Item">A glyph index or figure unit, which may be out of range.</param>
    /// <param name="Position">How far down the page it sits.</param>
    /// <param name="Described">Whether it has a description and a second item.</param>
    private sealed record Shape(PdfSemanticRole Role, int Parent, int Item, int Position, bool Described);
}
