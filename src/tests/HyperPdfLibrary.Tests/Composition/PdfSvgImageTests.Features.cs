// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the shapes, styles, paints, references, text and path data the SVG reader knows, and how it warns about the rest.</summary>
public sealed partial class PdfSvgImageTests
{
    /// <summary>The number of texts in the feature picture that draw something.</summary>
    private const int FeatureTexts = 5;

    /// <summary>The side of the viewport of the alignment tests.</summary>
    private const float AlignBox = 100F;

    /// <summary>The height of the view box of the alignment tests, twice the viewport's.</summary>
    private const float TallBox = 200F;

    /// <summary>How far the half-width picture of the alignment tests is moved to be centred.</summary>
    private const float CentredShift = 25F;

    /// <summary>The path data budget of the path data tests.</summary>
    private const int PathBudget = 1000;

    /// <summary>A picture that uses every element, style and paint the reader knows, and some it does not.</summary>
    private const string Features = """
        <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100%" height="abc" viewBox="0 0 100 100">
          <defs>
            <linearGradient id="base" spreadMethod="reflect" gradientTransform="rotate(10)">
              <stop offset="0" stop-color="red" stop-opacity="0.5"/><stop offset="100%" stop-color="blue"/>
            </linearGradient>
            <linearGradient id="child" xlink:href="#base" x1="10" x2="90" gradientUnits="userSpaceOnUse"/>
            <linearGradient id="one"><stop offset="0.5" stop-color="green"/></linearGradient>
            <linearGradient id="empty"/>
            <linearGradient id="twisted" gradientTransform="spin(1)"><stop stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
            <radialGradient id="round" fx="0.3" fy="0.3"><stop stop-color="white"/><stop offset="1" stop-color="black"/></radialGradient>
            <clipPath id="odd" transform="translate(1 1)"><rect width="50" height="50" clip-rule="evenodd" transform="scale(1)"/></clipPath>
            <clipPath id="boxed" clipPathUnits="objectBoundingBox"><rect width="1" height="1"/></clipPath>
            <symbol id="dot"><circle r="5" cx="5" cy="5"/></symbol>
            <rect id="tile" width="5" height="5"/>
          </defs>
          <g transform="translate(1 1)" stroke-miterlimit="4" stroke-dasharray="2 1 3" stroke-dashoffset="1" opacity="0.5"
         style="fill: red !important; stroke:blue; stroke-width:2; stroke-linecap:round; stroke-linejoin:bevel; fill-opacity:50%; stroke-opacity:0.8; bad">
            <rect x="1" y="1" width="20" height="10" rx="3"/>
            <rect width="20" height="10" ry="2"/>
            <rect width="0" height="10"/>
            <circle r="0"/>
            <ellipse rx="5" ry="3" cx="50" cy="50"/>
            <line x1="0" y1="0" x2="10" y2="10"/>
            <polyline points="0,0 10,10 20,0"/>
            <polygon points="0,0 10,10 20,0" fill-rule="evenodd"/>
            <path d="M0 0 L10 10 C 1 2 3 4 5 6 S 7 8 9 10 m 5 5 l 1 1 Z"/>
            <path d="M0 0 L"/>
          </g>
          <a><switch><svg x="5" y="5"><rect width="2" height="2" fill="currentColor" color="green"/></svg></switch></a>
          <use href="#dot" x="2"/><use xlink:href="#tile" y="3"/><use href="#missing"/>
          <rect width="5" height="5" fill="url(#child)" stroke="url(#one)"/>
          <rect width="5" height="5" fill="url(#round)"/>
          <rect width="5" height="5" fill="url(#missing) green"/>
          <rect width="5" height="5" fill="url(#missing)"/>
          <rect width="5" height="5" fill="url(#empty)"/>
          <rect width="5" height="5" fill="url(#twisted)"/>
          <rect width="5" height="5" fill="sparkly"/>
          <rect width="5" height="5" clip-path="url(#odd)"/>
          <rect width="5" height="5" clip-path="url(#boxed)"/>
          <rect width="5" height="5" clip-path="url(#nothing)"/>
          <g color="sparkly" font-style="oblique"><g font-style="normal"><rect width="5" height="5" fill="currentColor"/></g></g>
          <rect width="5" height="5" clip-path="url(#odd"/>
          <rect width="5" height="5" clip-path="#odd)"/>
          <pazh/><rezt/><linx/><zath/><zect/><zine/><circlx/><zircle/><ellipsx/><zllipse/><polylinx/><zolyline/><polygox/><zolygon/><zzzzz/>
          <g visibility="hidden"><rect width="5" height="5"/></g>
          <symbol id="ghost" visibility="hidden"><rect width="5" height="5"/></symbol><use href="#ghost"/>
          <patx/><pxth/><rext/><rxct/><linz/><lxne/><circxe/><cixcle/><ellxpse/><elxipse/><polyxon/><polxgon/><polxline/><polylxne/><zzz/><zzzzzzzzz/>
          <rect width="5" height="5" display="none"/>
          <rect width="5" height="5" visibility="hidden"/>
          <rect width="5" height="5" transform="spin(3)"/>
          <rect width="5" height="5" fill="none" stroke="none"/>
          <rect width="wide" height="5"/>
          <rect width="5" height="5" stroke="black" stroke-dasharray="none" stroke-linecap="square" stroke-linejoin="miter"/>
          <rect width="5" height="5" stroke="black" stroke-dasharray="-1 2" stroke-linecap="butt" stroke-linejoin="round"/>
          <rect width="5" height="5" stroke="black" stroke-dasharray="0 0" stroke-width="0"/>
          <text x="5 6" y="20" font-family="Courier New" font-weight="bold" font-style="italic" text-anchor="middle" font-size="12">Hello <tspan>world</tspan></text>
          <text x="5" y="30" font-family="Times" font-weight="700" text-anchor="end">serif</text>
          <text x="5" y="40" font-family="Helvetica" text-anchor="start" font-weight="300" font-size="-1">sans</text>
          <text x="5" y="50" font-family="sans-serif" font-weight="bolder">plain</text>
          <text x="5" y="60" fill="none">hidden</text>
          <text>   </text>
          <text fill="url(#child)">shaded</text>
        </svg>
        """;

    /// <summary>Every element, style and paint the reader knows is read and written, and what it does not know is warned about.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EveryFeatureIsReadAndWritten()
    {
        var image = PdfSvgImage.Parse(Features);
        var creator = CompositionKit.CreateCreator(false);

        var (_, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, image.ToBlock()), null);
        var warnings = string.Join("\n", image.Warnings);

        await Assert.That(report.Diagnostics.Where(static d => d.Severity == PdfComposeSeverity.Error)).IsEmpty();
        await Assert.That(image.Scene.Items.OfType<SvgText>().Count()).IsEqualTo(FeatureTexts);
        await Assert.That(warnings).Contains("height");
        await Assert.That(warnings).Contains("missing");
        await Assert.That(warnings).Contains("sparkly");
        await Assert.That(warnings).Contains("bounding box");
        await Assert.That(warnings).Contains("padded");
        await Assert.That(warnings).Contains("opaque");
        await Assert.That(warnings).Contains("spin");
        await Assert.That(warnings).Contains("wide");
        await Assert.That(warnings).Contains("polygox");
    }

    /// <summary>A wide picture without a size, with values that cannot be read, is fitted to its column and drawn with defaults.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnreadableValuesFallBackToDefaults()
    {
        const string Svg = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2000 100">
              <defs>
                <linearGradient id="odd" gradientUnits="objectBoundingBox" x1="abc"><stop stop-color="nope"/><stop offset="1" stop-color="red"/></linearGradient>
                <linearGradient id="user" gradientUnits="userSpaceOnUse" x2="abc"><stop stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
                <clipPath id="clip"><circle r="40" cx="50" cy="50" fill-rule="evenodd"/></clipPath>
              </defs>
              <polygon/><path/>
              <circle r="30" cx="50" cy="50" fill="url(#odd)" fill-rule="evenodd" stroke="url(#user)" stroke-dasharray="2 1"/>
              <rect width="5" height="5" fill="url(#odd" opacity="1e99" font-weight="abc"/>
              <rect width="5" height="5" clip-path="none"/>
              <rect width="5" height="5" fill="url(#user)" clip-path="url(#clip)"/>
            </svg>
            """;
        var image = PdfSvgImage.Parse(Svg);
        var creator = CompositionKit.CreateCreator(false);

        var (_, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, image.ToBlock()), null);

        await Assert.That(report.Diagnostics).IsEmpty();
        await Assert.That(image.Width).IsGreaterThan(CompositionKit.PageWidth);
    }

    /// <summary>An empty or short alignment is read as centred.</summary>
    /// <param name="aspect">The preserveAspectRatio value.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(" ")]
    [Arguments("odd")]
    public async Task OtherAlignmentsAreCentred(string aspect)
    {
        var view = SvgViewBox.Fit(aspect, new(0F, 0F, AlignBox, TallBox), new(AlignBox, AlignBox), out _);

        await Assert.That(view.M31).IsEqualTo(CentredShift);
    }

    /// <summary>A document whose root is not an svg element is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OtherRootsAreRefused() =>
        await Assert.That(static () => PdfSvgImage.Parse("<html/>")).Throws<FormatException>();

    /// <summary>Path data is read as far as it is well formed.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="expected">Whether all of it is read.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("M0 0 5 5 m1 1 2 2 L 3 3 H 4 h 1 V 4 v 1 C1 1 2 2 3 3 S 4 4 5 5 Q 1 1 2 2 T 3 3 A 5 5 0 1 0 20 0 a 5 5 0 0 1 -5 5 Z", true)]
    [Arguments("M0 0 A 1 1 0 0 1 50 0 A 0 1 0 0 1 60 0 A 1 1 0 0 0 60 0", true)]
    [Arguments("M0 0 A 10 10 0 0 0 10 0 A 10 10 0 0 1 0 0 A 10 10 0 1 0 10 0 A 10 10 0 1 1 0 0", true)]
    [Arguments("M0 0 A 10 10 0 0 1 0 10 A 10 10 0 1 0 0 0 A 5 5 0 0 1 10 0", true)]
    [Arguments("5 5", false)]
    [Arguments("M0 0 z 5", false)]
    [Arguments("M0 0 L 1", false)]
    [Arguments("M0 0 l 1", false)]
    [Arguments("M0 0 H", false)]
    [Arguments("M0 0 C1 1 2 2", false)]
    [Arguments("M0 0 S1 1", false)]
    [Arguments("M0 0 Q1 1", false)]
    [Arguments("M0 0 T", false)]
    [Arguments("M", false)]
    [Arguments("M0 0 A1 1 0 0 1", false)]
    [Arguments("M0 0 X 1", false)]
    [Arguments("M0 0 B 1", false)]
    [Arguments("M0 0 D 1", false)]
    [Arguments("M0 0 G 1", false)]
    [Arguments("M0 0 K 1", false)]
    [Arguments("M0 0 N 1", false)]
    [Arguments("M0 0 P 1", false)]
    [Arguments("M0 0 R 1", false)]
    [Arguments("M0 0 U 1", false)]
    [Arguments("M0 0 W 1", false)]
    [Arguments("M0 0 Y 1", false)]
    [Arguments("M0 0 # 1", false)]
    [Arguments("M0 0 ~ 1", false)]
    [Arguments("M0 0 \u00E9 1", false)]
    [Arguments("M0 0 A 0.001 0.001 0 0 1 0.002 0", true)]
    public async Task PathDataIsReadAsFarAsItIsWellFormed(string data, bool expected)
    {
        var segments = new List<SvgSegment>();
        var budget = PathBudget;

        await Assert.That(SvgPathData.Read(data, segments, ref budget)).IsEqualTo(expected);
    }

    /// <summary>Path data longer than its budget is cut off.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PathDataOverItsBudgetIsCut()
    {
        var segments = new List<SvgSegment>();
        var budget = 1;

        await Assert.That(SvgPathData.Read("M0 0 L1 1 L2 2 L3 3", segments, ref budget)).IsFalse();
    }
}
