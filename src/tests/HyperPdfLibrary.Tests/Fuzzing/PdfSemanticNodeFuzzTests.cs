// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that semantic nodes preserve reading order, text descriptions and the original glyph indices.</summary>
public sealed class PdfSemanticNodeFuzzTests
{
    /// <summary>Maximum number of fragments in a paragraph.</summary>
    private const int MaxFragments = 8;

    /// <summary>Adding a node sets its parent without changing its text, layout measurements or inferred hints.</summary>
    [Test]
    public void AddingAChildPreservesItsReadingHints() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Pick(Enum.GetValues<PdfTextAlignment>())),
            Gen.Const(shape.Pick(Enum.GetValues<PdfListNumbering>())),
            Gen.Const(shape.Pick("en", "fr")))).Sample(
            static (value, alignment, numbering, hint) =>
            {
                var parent = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0);
                var child = new PdfSemanticNode(PdfSemanticRole.Content, PdfNodeOrigin.Inferred, 0)
                {
                    Level = value,
                    Mcid = value,
                    RowSpan = value + 1,
                    ActualText = hint,
                    InferredAlternateText = hint,
                    InferredLanguage = hint,
                    Alignment = alignment,
                    ListNumbering = numbering,
                };
                parent.Add(child);
                return ReferenceEquals(child.Parent, parent) && child.Level == value && child.Mcid == value && child.RowSpan == value + 1 && child.ActualText == hint
                    && child.InferredAlternateText == hint && child.InferredLanguage == hint && child.Language is null && child.Alignment == alignment && child.ListNumbering == numbering;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Joining several empty children yields the empty string without manufacturing a separating space.</summary>
    [Test]
    public void EmptyChildrenHaveNoJoinedText() =>
        Gen.Int[1, MaxFragments].Sample(static count =>
        {
            var parent = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0);
            for (var i = 0; i <= count; i++)
            {
                parent.Add(new(PdfSemanticRole.Content, PdfNodeOrigin.Tagged, 0));
            }

            parent.JoinChildText();
            return parent.Text.Length == 0;
        });

    /// <summary>Child fragments are joined with one space only where words would otherwise touch. Empty fragments add nothing.</summary>
    [Test]
    public void ChildTextPreservesExistingWhitespace() =>
        Gen.OneOf("word", " leading", "trailing\t", string.Empty, " ").Array[0, MaxFragments].Sample(static parts =>
        {
            var parent = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0);
            var expected = new StringBuilder();
            for (var index = 0; index < parts.Length; index++)
            {
                var child = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0) { Text = parts[index] };
                child.SetItems([index]);
                parent.Add(child);
                if (parts[index].Length == 0)
                {
                    continue;
                }

                if (expected.Length > 0 && !char.IsWhiteSpace(expected[^1]) && !char.IsWhiteSpace(parts[index][0]))
                {
                    _ = expected.Append(' ');
                }

                _ = expected.Append(parts[index]);
            }

            parent.JoinChildText();
            List<int> indices = [];
            parent.CollectItems(indices);
            return parent.SpokenText == expected.ToString() && parent.Text == parent.SpokenText && indices.SequenceEqual(Enumerable.Range(0, parts.Length))
                && parent.GetGlyphText([]) is null && parent.Items.IsEmpty;
        });

    /// <summary>The replacement text has first priority. Only figures and formulae prefer their description to nonempty drawn text.</summary>
    [Test]
    public void SpokenTextChoosesTheAppropriateSource() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(PdfSemanticRole.Figure, PdfSemanticRole.Formula, PdfSemanticRole.Paragraph)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (role, tagged, alt, inferred, replacement, drawn) =>
            {
                var element = tagged ? WtpdfTableScanFuzzTests.Element("P") : null;
                element?.AlternateText = alt ? "element" : null;
                element?.Language = "fr";
                var node = new PdfSemanticNode(role, PdfNodeOrigin.Tagged, 0)
                {
                    Element = element,
                    ActualText = replacement ? "replacement" : null,
                    InferredAlternateText = inferred ? "inferred" : null,
                    FieldLabel = "field",
                };
                var page = new PdfMarkedContentPage(0, "x", [new(default, 0, false, 0, drawn ? 1 : 0, 1)], McidGraphics.Empty, false, new([], [], 1, 1), default);
                node.SetGlyphs(page, [0]);
                var description = tagged && alt ? "element" : null;
                description ??= inferred ? "inferred" : null;
                var preferred = role != PdfSemanticRole.Paragraph ? description : null;
                var spoken = replacement ? "replacement" : preferred;
                spoken ??= drawn ? "x" : description ?? "field";
                return node.SpokenText == spoken && node.AlternateText == description && node.Language == (tagged ? "fr" : null)
                    && node.GetGlyphText([0]) == (drawn ? "x" : string.Empty) && node.Items.SequenceEqual([0]);
            });
}
