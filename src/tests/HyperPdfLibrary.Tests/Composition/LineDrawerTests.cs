// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what is drawn round the words of a line: highlights, strikeouts and tab leaders.</summary>
public sealed class LineDrawerTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>A tab stop far enough along for a leader.</summary>
    private const float FarStop = 150F;

    /// <summary>A tab stop too close for one leader mark.</summary>
    private const float NearStop = 0.5F;

    /// <summary>The fills of the highlight test: the highlight and the strikeout bar.</summary>
    private const int FillsDrawn = 2;

    /// <summary>A highlighted run is painted behind, and a struck-out run has a bar through it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HighlightsAndStrikeoutsAreDrawn()
    {
        var highlighted = new PdfRun("marked") { Format = new() { Highlight = PdfCanvasColor.Rgb(1F, 1F, 0F) } };
        var struck = new PdfRun(" struck") { Format = new() { Strikeout = true } };

        var commands = Commands(PdfParagraph.Of(new PdfRun("plain "), highlighted, struck));

        // The highlight and the strikeout bar are both fills.
        await Assert.That(commands.OfType<FillCommand>().Count()).IsEqualTo(FillsDrawn);
    }

    /// <summary>A line leader is a stroke, a dotted or dashed leader is text, and a tab too narrow for one mark has no leader.</summary>
    /// <param name="leader">The leader.</param>
    /// <param name="stop">Where the tab stop is.</param>
    /// <param name="strokes">The strokes expected.</param>
    /// <param name="marks">The leader texts expected.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfTabLeader.Line, FarStop, 1, 0)]
    [Arguments(PdfTabLeader.Dots, FarStop, 0, 1)]
    [Arguments(PdfTabLeader.Dashes, FarStop, 0, 1)]
    [Arguments(PdfTabLeader.Dots, NearStop, 0, 0)]
    public async Task TabLeadersFillTheirTab(PdfTabLeader leader, float stop, int strokes, int marks)
    {
        var paragraph = PdfParagraph.Of(PdfTab.Instance, new PdfRun("end")) with
        {
            Format = new() { TabStops = [new PdfTabStop(stop, PdfTabAlignment.Left, leader)] },
        };

        var commands = Commands(paragraph);

        await Assert.That(commands.OfType<StrokeCommand>().Count()).IsEqualTo(strokes);
        await Assert.That(commands.OfType<TextCommand>().Count(static t => t.Text.Trim('.', '-', ' ').Length == 0)).IsEqualTo(marks);
    }

    /// <summary>Lays a paragraph out and gets what its page draws.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The commands.</returns>
    private static List<DrawCommand> Commands(PdfParagraph paragraph)
    {
        var creator = CompositionKit.CreateCreator(false);
        return CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages[0].Commands;
    }
}
