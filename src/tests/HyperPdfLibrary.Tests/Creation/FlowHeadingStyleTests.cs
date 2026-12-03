// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Per-heading colours, line backgrounds and status badges on <see cref="PdfFlowHeading"/>.</summary>
public sealed class FlowHeadingStyleTests
{
    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 30F;

    /// <summary>The body size of the test flows.</summary>
    private const float BodySize = 11F;

    /// <summary>The line pitch as a multiple of the font size.</summary>
    private const float LineSpacing = 1.4F;

    /// <summary>The size of a level 1 heading as a multiple of the body size.</summary>
    private const float LevelOneScale = 1.9F;

    /// <summary>The pixels in from the margin where a fill is sampled, clear of any text.</summary>
    private const int SampleInset = 2;

    /// <summary>The level above which a channel counts as full.</summary>
    private const byte Full = 200;

    /// <summary>The level below which a channel counts as empty.</summary>
    private const byte Empty = 60;

    /// <summary>One half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>A colour level above the allowed range.</summary>
    private const float OutOfRange = 2F;

    /// <summary>The label of the badges.</summary>
    private const string Pass = "PASS";

    /// <summary>A badge label too wide to leave room for heading text.</summary>
    private const int WideLabelLetters = 60;

    /// <summary>The number of words in a heading long enough to wrap.</summary>
    private const int LongHeadingWords = 12;

    /// <summary>A red badge box.</summary>
    private static readonly PdfRgbColor Red = new(1F, 0F, 0F);

    /// <summary>A green line background.</summary>
    private static readonly PdfRgbColor Green = new(0F, 1F, 0F);

    /// <summary>A blue heading colour.</summary>
    private static readonly PdfRgbColor Blue = new(0F, 0F, 1F);

    /// <summary>Gets the height in pixels of a level 1 heading's line.</summary>
    private static int HeadingLine => (int)(BodySize * LevelOneScale * LineSpacing);

    /// <summary>A heading's own colour wins over <see cref="PdfFlowOptions.HeadingColor"/>, which still colours the other headings.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingColorOverridesTheSharedColor()
    {
        var render = Render([new PdfFlowHeading(1, "Red heading") { Color = Red }, new PdfFlowHeading(1, "Blue heading")], false, static options => options with { HeadingColor = Blue });

        const int firstLineBottom = (int)Margin + 1;
        await Assert.That(HasColor(render, (int)Margin, firstLineBottom + HeadingLine, static p => p.Red > Full && p.Blue < Empty)).IsTrue();
        await Assert.That(HasColor(render, firstLineBottom + HeadingLine, render.Height - 1, static p => p.Blue > Full && p.Red < Empty)).IsTrue();
        await Assert.That(HasColor(render, firstLineBottom + HeadingLine, render.Height - 1, static p => p.Red > Full && p.Blue < Empty)).IsFalse();
    }

    /// <summary>A heading's background fills each of its lines between the margins and nothing outside them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BackgroundFillsTheHeadingLinesBetweenTheMargins()
    {
        var render = Render([new PdfFlowHeading(1, "Results") { Background = Green }], false, null);
        var row = (int)(Margin + (HeadingLine * Half));

        var inside = CreationTestKit.PixelAt(render, (int)(PageWidth - Margin) - SampleInset, row);
        var outside = CreationTestKit.PixelAt(render, (int)(PageWidth - Margin) + SampleInset, row);
        await Assert.That(inside.Green > Full && inside.Red < Empty).IsTrue().Because(inside.ToString());
        await Assert.That(outside.Red > Full && outside.Green > Full && outside.Blue > Full).IsTrue().Because(outside.ToString());
    }

    /// <summary>A badge's box ends at the right margin for a right-aligned heading, and its label is part of the page text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BadgeSitsAfterTheHeadingText()
    {
        var heading = new PdfFlowHeading(1, "Results") { Badge = new(Pass, Red) };
        var pdf = Create([heading], false, static options => options with { HeadingAlignment = PdfTableAlignment.Right });
        var render = RenderAt(pdf);
        var box = CreationTestKit.PixelAt(render, (int)(PageWidth - Margin) - SampleInset, (int)(Margin + (HeadingLine * Half)));

        await Assert.That(box.Red > Full && box.Green < Empty).IsTrue().Because(box.ToString());
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains(Pass);
    }

    /// <summary>A long heading wraps short of its badge, so the badge stays inside the margins on the last line.</summary>
    /// <param name="alignment">The heading alignment.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfTableAlignment.Left)]
    [Arguments(PdfTableAlignment.Center)]
    public async Task WrappedHeadingKeepsItsBadgeInsideTheMargins(PdfTableAlignment alignment)
    {
        var text = string.Join(' ', Enumerable.Repeat("Quarterly", LongHeadingWords));
        var label = new PdfFlowBadge(Pass, Red) { Color = PdfRgbColor.Black, FontSize = BodySize };
        var render = Render([new PdfFlowHeading(1, text) { Badge = label }], false, options => options with { HeadingAlignment = alignment });

        await Assert.That(HasColor(render, 0, render.Height - 1, static p => p.Red > Full && p.Green < Empty)).IsTrue();
        await Assert.That(HasColorInColumns(render, (int)(PageWidth - Margin) + 1, (int)PageWidth - 1, static p => p.Red > Full && p.Green < Empty)).IsFalse();
    }

    /// <summary>In a tagged PDF/UA document the fills are artifacts and the badge label is part of the heading, so the claim holds.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TaggedHeadingWithBadgeAndBackgroundKeepsTheClaim()
    {
        var creator = new PdfDocumentCreator(new() { Title = "Tagged", Language = "en", Tagged = true, UaClaim = PdfUaConformance.Part2 });
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var heading = new PdfFlowHeading(1, "Build") { Background = Green, Badge = new(Pass, Red) { Font = font } };
        _ = PdfTextFlow.Add(creator, [heading, new PdfFlowParagraph("Body")], CreateOptions(font, null), CancellationToken.None);
        var report = creator.Finish();
        var pdf = creator.ToArray();

        await Assert.That(report.ClaimsPdfUa).IsTrue().Because(string.Join(' ', report.Notes));
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains(Pass);
    }

    /// <summary>A heading deconstructs into its level and text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingDeconstructsIntoLevelAndText()
    {
        const int subLevel = 2;
        var (level, text) = new PdfFlowHeading(subLevel, "Scope") { Color = Blue };

        await Assert.That(level).IsEqualTo(subLevel);
        await Assert.That(text).IsEqualTo("Scope");
    }

    /// <summary>Bad heading colours and bad badges are refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InvalidStylesThrow()
    {
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Color = new(OutOfRange, 0F, 0F) }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Background = new(0F, -1F, 0F) }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(null!, Red) }], false, null)).Throws<ArgumentNullException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new("A\nB", Red) }], false, null)).Throws<ArgumentException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new("A\rB", Red) }], false, null)).Throws<ArgumentException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(Pass, new(0F, 0F, OutOfRange)) }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(Pass, Red) { Color = new(-1F, 0F, 0F) } }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(Pass, Red) { FontSize = 0F } }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(Pass, Red) { FontSize = float.NaN } }], false, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create([new PdfFlowHeading(1, "a") { Badge = new(new string('W', WideLabelLetters), Red) }], false, null)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Lays out blocks and renders the first page.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <param name="tagged">Whether the document is tagged.</param>
    /// <param name="configure">Changes the options, or <see langword="null"/> to keep them.</param>
    /// <returns>The pixels.</returns>
    private static RenderedImage Render(PdfFlowBlock[] blocks, bool tagged, Func<PdfFlowOptions, PdfFlowOptions>? configure) => RenderAt(Create(blocks, tagged, configure));

    /// <summary>Lays out blocks.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <param name="tagged">Whether the document is tagged.</param>
    /// <param name="configure">Changes the options, or <see langword="null"/> to keep them.</param>
    /// <returns>The document.</returns>
    private static byte[] Create(PdfFlowBlock[] blocks, bool tagged, Func<PdfFlowOptions, PdfFlowOptions>? configure)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default with { Tagged = tagged });
        var options = CreateOptions(creator.EmbedFont(CreationTestKit.OpenFont()), configure);
        _ = PdfTextFlow.Add(creator, blocks, options, CancellationToken.None);
        return creator.ToArray();
    }

    /// <summary>Makes the flow options of the test pages.</summary>
    /// <param name="font">The body font.</param>
    /// <param name="configure">Changes the options, or <see langword="null"/> to keep them.</param>
    /// <returns>The options.</returns>
    private static PdfFlowOptions CreateOptions(PdfCanvasFont font, Func<PdfFlowOptions, PdfFlowOptions>? configure)
    {
        var options = new PdfFlowOptions(font) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = Margin, BodySize = BodySize, LineSpacing = LineSpacing };
        return configure is null ? options : configure(options);
    }

    /// <summary>Renders the first page at one pixel per point.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>The pixels.</returns>
    private static RenderedImage RenderAt(byte[] pdf)
    {
        using var page = new RenderTestPage(pdf);
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(page.Document, 0), 0, 1F, out var width, out var height);
        return page.RenderTile(new(0, 1F, 0, 0, 0, PdfRenderFlags.None), width, height);
    }

    /// <summary>Determines whether any pixel in a band of rows matches a colour test.</summary>
    /// <param name="image">The render.</param>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The last row.</param>
    /// <param name="match">The colour test.</param>
    /// <returns><see langword="true"/> when a pixel matches.</returns>
    private static bool HasColor(RenderedImage image, int top, int bottom, Func<PixelColor, bool> match)
    {
        for (var y = top; y <= bottom; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (match(CreationTestKit.PixelAt(image, x, y)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Determines whether any pixel in a band of columns matches a colour test.</summary>
    /// <param name="image">The render.</param>
    /// <param name="left">The first column.</param>
    /// <param name="right">The last column.</param>
    /// <param name="match">The colour test.</param>
    /// <returns><see langword="true"/> when a pixel matches.</returns>
    private static bool HasColorInColumns(RenderedImage image, int left, int right, Func<PixelColor, bool> match)
    {
        for (var x = left; x <= right; x++)
        {
            for (var y = 0; y < image.Height; y++)
            {
                if (match(CreationTestKit.PixelAt(image, x, y)))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
