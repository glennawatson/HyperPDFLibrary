// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Tagged;

/// <summary>Checks how reading-structure nodes gather captions and text.</summary>
public sealed class PdfSemanticNodeTests
{
    /// <summary>A caption above a figure goes first among its children, and one below goes last.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CaptionsGoFirstOrLast()
    {
        var figure = Node(PdfSemanticRole.Figure, string.Empty);
        figure.Add(Node(PdfSemanticRole.Content, "picture"));

        figure.AddCaption(Node(PdfSemanticRole.Paragraph, "Above"), true);
        figure.AddCaption(Node(PdfSemanticRole.Paragraph, "Below"), false);

        await Assert.That(figure.Children.Select(static c => c.Text).ToArray()).IsEquivalentTo(["Above", "picture", "Below"]);
        await Assert.That(figure.Children[^1].Role).IsEqualTo(PdfSemanticRole.Caption);
    }

    /// <summary>A node with no text or alternative text is spoken by its field label, else as nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SpokenTextFallsBackToTheFieldLabel()
    {
        var labelled = Node(PdfSemanticRole.FormField, string.Empty);
        labelled.FieldLabel = "Name";

        await Assert.That(labelled.SpokenText).IsEqualTo("Name");
        await Assert.That(Node(PdfSemanticRole.FormField, string.Empty).SpokenText).IsEqualTo(string.Empty);
    }

    /// <summary>A node that joins its children's text is empty when every child is.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JoinedTextOfEmptyChildrenIsEmpty()
    {
        var node = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0);
        node.Add(Node(PdfSemanticRole.Content, string.Empty));
        node.Add(Node(PdfSemanticRole.Content, string.Empty));
        node.JoinChildText();

        await Assert.That(node.Text).IsEqualTo(string.Empty);
    }

    /// <summary>A node with no drawn content has no glyph text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GlyphTextNeedsDrawnContent()
    {
        var node = Node(PdfSemanticRole.Paragraph, "Text");
        node.SetItems([0]);

        await Assert.That(node.GetGlyphText([0])).IsNull();
    }

    /// <summary>Makes a node.</summary>
    /// <param name="role">The role.</param>
    /// <param name="text">The text.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text) => new(role, PdfNodeOrigin.Inferred, 0) { Text = text };
}
