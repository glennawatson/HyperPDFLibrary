// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Draws generated SVG with odd shapes, units, path commands, tiny arcs, clips, gradients and groups that use one another
/// many times. Each is drawn into a document or refused.
/// </summary>
public sealed class SvgShapeFuzzTests
{
    /// <summary>The longest tape a picture is built from.</summary>
    private const int TapeLength = 400;

    /// <summary>The number of pictures.</summary>
    private const int Samples = 3000;

    /// <summary>The height of the page.</summary>
    private const float PageHeight = 200F;

    /// <summary>The number of documents of misspellings and arcs, each holding every one of its kind.</summary>
    private const int MisspellingSamples = 60;

    /// <summary>The largest radius and rotation of an arc.</summary>
    private const int MostRadius = 90;

    /// <summary>The most levels of groups that use the level below.</summary>
    private const int MostLevels = 5;

    /// <summary>The most times a level uses the level below.</summary>
    private const int MostUses = 8;

    /// <summary>The most shapes.</summary>
    private const int MostShapes = 4;

    /// <summary>The most path commands.</summary>
    private const int MostCommands = 6;

    /// <summary>The most numbers after a command.</summary>
    private const int MostNumbers = 7;

    /// <summary>The most characters and elements the small limits allow.</summary>
    private const int SmallLimit = 2_000;

    /// <summary>The numbers a picture is made of.</summary>
    private static readonly string[] Numbers = ["0", "1", "10", "50", "-5", "1e-25", "1e-30", "3.5", "200", "1e30"];

    /// <summary>The units of a length, and some that are not units.</summary>
    private static readonly string[] Units = [string.Empty, "px", "%", "pt", "pc", "mm", "cm", "in", "em", "ex", "q", "pz", "iz", "ez", "cz", "mz", "zz"];

    /// <summary>The units a length can be in.</summary>
    private static readonly string[] KnownUnits = [string.Empty, "px", "%", "pt", "pc", "mm", "cm", "in", "em"];

    /// <summary>The names of the shapes.</summary>
    private static readonly string[] Shapes = ["path", "rect", "circle", "ellipse", "line", "polyline", "polygon"];

    /// <summary>The large and sweep flags of an arc.</summary>
    private static readonly string[] ArcFlags = ["0 0", "0 1", "1 0", "1 1"];

    /// <summary>The elements, and some names that are close to them.</summary>
    private static readonly string[] Names =
    [
        "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "image", "recx", "rxct", "circlf", "cxrcle", "linf", "lxne", "patx", "pbth", "polylinf",
        "polygox", "ellipsx", "exlipse",
    ];

    /// <summary>The path commands, and letters that are not commands.</summary>
    private static readonly char[] Commands = ['M', 'm', 'L', 'l', 'H', 'h', 'V', 'v', 'C', 'c', 'S', 's', 'Q', 'q', 'T', 't', 'A', 'a', 'Z', 'z', 'B', 'x'];

    /// <summary>A length in any unit is a finite number of pixels, or is refused.</summary>
    [Test]
    public void LengthsInAnyUnitAreReadOrRefused() =>
        Gen.Select(Gen.Int[0, MostNumbers], Gen.Char['a', 'z']).Sample(
            static (number, letter) => Array.TrueForAll(KnownUnits, unit => Array.TrueForAll(
                Variants(unit, letter),
                variant =>
                {
                    var read = SvgValues.TryReadLength($"{number}{variant}", PageHeight, PageHeight, out var pixels);
                    return read == KnownUnits.Contains(variant, StringComparer.Ordinal) && (!read || float.IsFinite(pixels));
                })),
            iter: MisspellingSamples);

    /// <summary>A shape's name with one letter changed, added or left off is drawn or skipped.</summary>
    [Test]
    public void MisspeltShapesAreDrawnOrSkipped() =>
        Gen.Char['a', 'z'].Sample(
            static letter =>
            {
                var elements = Shapes.SelectMany(name => Variants(name, letter)).Where(static name => name.Length > 0);
                var body = string.Concat(elements.Select(static name => $"<{name} width=\"5\" height=\"5\" r=\"2\" d=\"M0 0H5\"/>"));
                var svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">{body}</svg>";
                return PdfSvgImage.Parse(svg, PdfSvgOptions.Default) is not null;
            },
            iter: MisspellingSamples);

    /// <summary>Radial gradients with a focus and without one are drawn.</summary>
    [Test]
    public void RadialGradientsWithAndWithoutAFocusAreDrawn() =>
        Gen.Select(Gen.Int[0, MostRadius], Gen.Int[0, MostRadius], Gen.Int[0, MostRadius]).Sample(
            static (radius, across, down) =>
            {
                const string Stops = "<stop offset='0'/><stop offset='1' stop-color='red'/>";
                var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><radialGradient id='a' r='{radius}%'>{Stops}</radialGradient>"
                    + $"<radialGradient id='b' r='{radius}%' fx='{across}%' fy='{down}%'>{Stops}</radialGradient>"
                    + "<rect width='5' height='5' fill='url(#a)'/><rect width='5' height='5' fill='url(#b)'/></svg>";
                return PdfSvgImage.Parse(svg, PdfSvgOptions.Default) is not null;
            },
            iter: MisspellingSamples);

    /// <summary>Arcs to a point almost where they start, and well away from it, are drawn for every pair of flags.</summary>
    [Test]
    public void ArcsOfAnyLengthAreDrawn() =>
        Gen.Select(Gen.Int[1, MostRadius], Gen.Int[1, MostRadius], Gen.Int[0, MostRadius]).Sample(
            static (first, second, turn) =>
            {
                var path = string.Concat(ArcFlags.Select(flags => $"M0 0A{first} {second} {turn} {flags} 0.00001 0M0 0A{first} {second} {turn} {flags} 10 10"));
                var svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><path d=\"{path}\"/></svg>";
                return PdfSvgImage.Parse(svg, PdfSvgOptions.Default) is not null;
            },
            iter: MisspellingSamples);

    /// <summary>Every picture is drawn or refused.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task EveryPictureIsDrawnOrRefused(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).SampleAsync(
            async tape =>
            {
                var choices = new Choices(tape);
                var svg = Picture(choices);
                var options = choices.Flag() ? PdfSvgOptions.Default : new() { MaximumElements = SmallLimit, MaximumLength = SmallLimit };
                PdfSvgImage image;
                try
                {
                    image = PdfSvgImage.Parse(svg, options);
                }
                catch (FormatException)
                {
                    return true;
                }

                var creator = CompositionKit.CreateCreator(false);
                var composition = CompositionKit.Compose(creator, PageHeight, new PdfCustomBlock(image));
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                return report.PageCount > 0 && creator.ToArray().Length > 0;
            },
            iter: Samples);

    /// <summary>Picks a length with a unit.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The text.</returns>
    private static string Length(Choices choices) => choices.Pick(Numbers) + (choices.Uncommon() ? choices.Pick(Units) : string.Empty);

    /// <summary>Builds a picture.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The SVG.</returns>
    private static string Picture(Choices choices)
    {
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'>");
        _ = svg.Append(CultureInfo.InvariantCulture, $"<clipPath id='c'><rect width='40' height='40' clip-rule='{choices.Pick("nonzero", "evenodd")}'/></clipPath>");
        var units = choices.Flag() ? "userSpaceOnUse" : "objectBoundingBox";
        _ = svg.Append(CultureInfo.InvariantCulture, $"<linearGradient id='g' gradientUnits='{units}' x1='{choices.Pick("0", "abc", "50%")}' x2='{Length(choices)}'>");
        _ = svg.Append("<stop offset='0'/><stop offset='1' stop-color='red'/></linearGradient><defs><g id='l0'>");
        var shapes = choices.Between(1, MostShapes);
        for (var i = 0; i < shapes; i++)
        {
            AppendShape(choices, svg);
        }

        _ = svg.Append("</g>");
        var levels = choices.Between(0, MostLevels);
        for (var level = 1; level <= levels; level++)
        {
            _ = svg.Append(CultureInfo.InvariantCulture, $"<g id='l{level}'>");
            var uses = choices.Between(1, MostUses);
            for (var i = 0; i < uses; i++)
            {
                _ = svg.Append(CultureInfo.InvariantCulture, $"<use href='#l{level - 1}'/>");
            }

            _ = svg.Append("</g>");
        }

        var clip = choices.Flag() ? " clip-path='url(#c)'" : string.Empty;
        return svg.Append(CultureInfo.InvariantCulture, $"</defs><use href='#l{levels}'{clip}/></svg>").ToString();
    }

    /// <summary>Adds one shape.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="svg">The picture.</param>
    private static void AppendShape(Choices choices, StringBuilder svg)
    {
        var name = choices.Pick(Names);
        _ = svg.Append(CultureInfo.InvariantCulture, $"<{name} width='{Length(choices)}' height='{Length(choices)}' r='{Length(choices)}' rx='{Length(choices)}'");
        _ = svg.Append(CultureInfo.InvariantCulture, $" x2='{Length(choices)}' points='0,0 {choices.Pick(Numbers)},{choices.Pick(Numbers)}' d='M0 0");
        var commands = choices.Between(0, MostCommands);
        for (var i = 0; i < commands; i++)
        {
            _ = svg.Append(choices.Pick(Commands));
            var numbers = choices.Between(0, MostNumbers);
            for (var n = 0; n < numbers; n++)
            {
                _ = svg.Append(CultureInfo.InvariantCulture, $" {choices.Pick(Numbers)}");
            }
        }

        var paint = choices.Flag() ? "url(#g)" : "black";
        _ = svg.Append(CultureInfo.InvariantCulture, $"' fill='{paint}' fill-rule='{choices.Pick("nonzero", "evenodd")}' stroke='{choices.Pick("none", "blue")}'/>");
        if (!choices.Uncommon())
        {
            return;
        }

        _ = svg.Append(CultureInfo.InvariantCulture, $"<path d='M0 0A{Tiny(choices)} {Tiny(choices)} 0 {Bit(choices)} {Bit(choices)} {Tiny(choices)} {Tiny(choices)}'/>");
    }

    /// <summary>Picks a flag of an arc.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>0 or 1.</returns>
    private static char Bit(Choices choices) => choices.Flag() ? '1' : '0';

    /// <summary>Picks a number so small that its square is nothing.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The text.</returns>
    private static string Tiny(Choices choices) => choices.Pick("1e-25", "1e-30", "0.001", "0", "1");

    /// <summary>Makes a word, every shorter start of it, and it with a letter changed or added at every place.</summary>
    /// <param name="word">The word.</param>
    /// <param name="letter">The letter to change to; a letter that is already there is swapped for one no word has.</param>
    /// <returns>The variants.</returns>
    private static string[] Variants(string word, char letter)
    {
        List<string> variants = [word, $"{word}{letter}", $"{word}Q"];
        for (var i = 0; i < word.Length; i++)
        {
            var other = word[i] == letter ? 'Q' : letter;
            variants.Add(word[..i]);
            variants.Add($"{word[..i]}{other}{word[(i + 1)..]}");
            variants.Add($"{word[..i]}Q{word[(i + 1)..]}");
        }

        return [.. variants];
    }
}
