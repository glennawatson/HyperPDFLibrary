// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Applies graphics state dictionaries with every entry, well and badly formed, and checks the state against what ISO
/// 32000-2 Table 53 says each entry does.
/// </summary>
public sealed class ContentExtendedGraphicsFuzzTests
{
    /// <summary>The largest random number tried either side of zero.</summary>
    private const int Range = 200;

    /// <summary>The value one hundred, the largest flatness and the divisor of the fractions.</summary>
    private const int Hundred = 100;

    /// <summary>The line cap set, and the second length of a dash.</summary>
    private const int Two = 2;

    /// <summary>A function that inverts its input.</summary>
    private const string Invert = "<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>";

    /// <summary>A function that keeps its input.</summary>
    private const string Keep = "<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>";

    /// <summary>The dictionary of a calculator function of two inputs, which a transfer function may not be.</summary>
    private const string TwoInputs = "<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1] >>";

    /// <summary>A value that is not a function.</summary>
    private const string NotAFunction = "<< /FunctionType 9 >>";

    /// <summary>A soft mask's group key.</summary>
    private const string GroupKey = "G";

    /// <summary>The blend mode each name selects.</summary>
    private static readonly string[] BlendNames =
    [
        "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn", "HardLight", "SoftLight", "Difference",
        "Exclusion", "Hue", "Saturation", "Color", "Luminosity",
    ];

    /// <summary>Numbers are clamped where the table says so, and a value of the wrong type leaves the entry alone or resets it as the default.</summary>
    [Test]
    public void NumericAndBooleanEntriesFollowTheTable() =>
        Gen.Int[-Range, Range].Sample(static value =>
        {
            using var lab = new StateLab();
            var half = value / (float)Hundred;
            var number = half.ToString(CultureInfo.InvariantCulture);
            var state = lab.Apply($"/LW {number} /LC 2 /LJ 1 /ML {number} /CA {number} /ca {number} /FL {value} /SM {number} /SA {value} /OPM 1");
            if (!Near(state.LineWidth, MathF.Max(0, half)) || state.LineCap != Two || state.LineJoin != 1 || !Near(state.MiterLimit, half)
                || !Near(state.StrokeAlpha, Math.Clamp(half, 0, 1)) || !Near(state.FillAlpha, Math.Clamp(half, 0, 1))
                || !Near(state.Flatness, Math.Clamp(value, 0, Hundred)) || !Near(state.Smoothness, Math.Clamp(half, 0, 1))
                || state.StrokeAdjustment != (value != 0) || state.OverprintMode != 1)
            {
                return false;
            }

            var wrong = lab.Apply("/LW /x /ML /x /CA /x /ca /x /FL /x /SM /x /SA /x /OPM 2 /OP (x) /op (x) /TK (x) /Unknown 1");
            return Near(wrong.LineWidth, 1F) && Near(wrong.StrokeAlpha, 1F) && Near(wrong.FillAlpha, 1F) && wrong.StrokeAdjustment == state.StrokeAdjustment
                && wrong.OverprintMode == state.OverprintMode && Near(wrong.Flatness, state.Flatness) && Near(wrong.Smoothness, state.Smoothness);
        });

    /// <summary>/OP sets both overprint flags unless /op is present, and /TK and /OPM keep only usable values.</summary>
    [Test]
    public void OverprintEntriesFollowTableFiftySeven() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (stroke, fill, knockout) =>
        {
            using var lab = new StateLab();
            var both = lab.Apply($"/OP {Text(stroke)} /TK {Text(knockout)} /OPM 0.5");
            if (both.StrokeOverprint != stroke || both.FillOverprint != stroke || both.TextKnockout != knockout)
            {
                return false;
            }

            var split = lab.Apply($"/OP {Text(stroke)} /op {Text(fill)}");
            var alone = lab.Apply($"/op {Text(!fill)}");
            return split.StrokeOverprint == stroke && split.FillOverprint == fill && alone.StrokeOverprint == stroke && alone.FillOverprint == !fill;
        });

    /// <summary>Every blend mode name, the old name of Normal and the first known name of an array select their mode.</summary>
    [Test]
    public void BlendModeIsTheFirstKnownName() =>
        Gen.Int[0, BlendNames.Length - 1].Sample(static pick =>
        {
            using var lab = new StateLab();
            for (var i = 0; i < BlendNames.Length; i++)
            {
                if (lab.Apply($"/BM /{BlendNames[i]}").BlendMode != (PdfBlendMode)i || lab.Apply($"/BM [/Unknown 5 /{BlendNames[i]} /Multiply]").BlendMode != (PdfBlendMode)i)
                {
                    return false;
                }
            }

            _ = lab.Apply($"/BM /{BlendNames[pick]}");
            return lab.Apply("/BM /Compatible").BlendMode == PdfBlendMode.Normal && lab.Apply("/BM /Unknown").BlendMode == PdfBlendMode.Normal
                && lab.Apply("/BM [/Unknown]").BlendMode == PdfBlendMode.Normal && lab.Apply("/BM []").BlendMode == PdfBlendMode.Normal
                && lab.Apply("/BM 5").BlendMode == PdfBlendMode.Normal;
        });

    /// <summary>A dash entry and a font entry apply only when both of their parts are present.</summary>
    [Test]
    public void DashAndFontNeedBothParts() =>
        Gen.Select(Gen.Int[1, Range], Gen.Int[0, Range]).Sample(static (length, phase) =>
        {
            using var lab = new StateLab();
            var state = lab.Apply($"/D [[{length} 2] {phase}] /Font [<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> {length}]");
            if (!state.Dash.Span.SequenceEqual([length, Two]) || !Near(state.DashPhase, phase) || state.Font is null || !Near(state.FontSize, length))
            {
                return false;
            }

            var ignored = lab.Apply("/D [[1]] /Font [<< >>]");
            var alsoIgnored = lab.Apply("/D 5 /Font [5 12]");
            var notLengths = lab.Apply("/D [1 2] /Font 5");
            if (!ignored.Dash.Span.SequenceEqual([length, Two]) || !alsoIgnored.Dash.Span.SequenceEqual([length, Two])
                || !Near(notLengths.FontSize, length) || !notLengths.Dash.Span.SequenceEqual([length, Two]))
            {
                return false;
            }

            var empty = lab.Apply($"/D [[] {phase}]");
            var zero = lab.Apply($"/D [[0 0] {phase}]");
            var many = lab.Apply($"/D [[{string.Join(' ', Enumerable.Repeat(length, Range))}] 0]");
            return empty.Dash.IsEmpty && zero.Dash.IsEmpty && Near(empty.DashPhase, phase) && many.Dash.Length == ContentGraphicsState.MaxDashEntries;
        });

    /// <summary>The intent and black point entries apply only when they are the names the table lists.</summary>
    [Test]
    public void ColourRenderingEntriesKeepOnlyNames() =>
        Gen.OneOf("Perceptual", "Saturation", "AbsoluteColorimetric", "RelativeColorimetric").Sample(static intent =>
        {
            using var lab = new StateLab();
            var icc = lab.Apply($"/RI /{intent} /UseBlackPtComp /ON");
            var expected = Enum.Parse<IccIntent>(intent);
            if (icc.RenderingIntent != expected || icc.BlackPointMode != BlackPointCompensationMode.On)
            {
                return false;
            }

            var kept = lab.Apply("/RI 5 /UseBlackPtComp /Bogus");
            var alsoKept = lab.Apply("/UseBlackPtComp 5");
            var off = lab.Apply("/UseBlackPtComp /OFF");
            var fallback = lab.Apply("/UseBlackPtComp /Default");
            return kept.RenderingIntent == expected && kept.BlackPointMode == BlackPointCompensationMode.On
                && alsoKept.BlackPointMode == BlackPointCompensationMode.On && off.BlackPointMode == BlackPointCompensationMode.Off
                && fallback.BlackPointMode == BlackPointCompensationMode.Default;
        });

    /// <summary>A halftone is a dictionary or stream, a name restores the default, and anything else is ignored.</summary>
    [Test]
    public void HalftoneKeepsDictionaries() =>
        Gen.Int[-Range, Range].Sample(static value =>
        {
            using var lab = new StateLab();
            var set = lab.Apply($"/HT << /HalftoneType {value} >>");
            var kept = lab.Apply($"/HT {value}");
            var cleared = lab.Apply("/HT /Default");
            return set.Halftone is not null && ReferenceEquals(kept.Halftone, set.Halftone) && cleared.Halftone is null;
        });

    /// <summary>
    /// A transfer function is a function or three, /TR2 taking precedence over /TR; the identity and a name mean none, and a
    /// value that is not usable is ignored.
    /// </summary>
    [Test]
    public void TransferFunctionsBuildTables() =>
        Gen.Byte.Sample(static level =>
        {
            using var lab = new StateLab();
            var inverted = lab.Apply($"/TR {Invert}").Transfer;
            if (inverted is null || inverted.Red[level] != byte.MaxValue - level || !inverted.IsUniform)
            {
                return false;
            }

            var mixed = lab.Apply($"/TR {Keep} /TR2 [{Invert} /Identity {Keep} {Keep}]").Transfer;
            if (mixed is null || mixed.Red[level] != byte.MaxValue - level || mixed.Green[level] != level || mixed.Blue[level] != level)
            {
                return false;
            }

            string[] ignored =
            [
                $"[{Invert} {Invert}]", $"[{Invert} {NotAFunction} {Invert}]", NotAFunction, "5",
            ];
            if (!ReferenceEquals(lab.ApplyTransfer(lab.Function(TwoInputs, "{ add }")).Transfer, mixed))
            {
                return false;
            }

            foreach (var value in ignored)
            {
                if (!ReferenceEquals(lab.Apply($"/TR2 {value}").Transfer, mixed))
                {
                    return false;
                }
            }

            return lab.Apply($"/TR {Keep}").Transfer is null && lab.Apply($"/TR {Invert}").Transfer is not null
                && lab.Apply("/TR2 /Default").Transfer is null;
        });

    /// <summary>Black generation and undercolour removal take a function, a name restores the default, and the second version of each wins.</summary>
    [Test]
    public void BlackGenerationAndRemovalPreferTheSecondKey() =>
        Gen.Bool.Sample(static second =>
        {
            using var lab = new StateLab();
            var suffix = second ? "2" : string.Empty;
            var set = lab.Apply($"/BG{suffix} {Invert} /UCR{suffix} {Invert}");
            var kept = lab.Apply($"/BG{suffix} {NotAFunction} /UCR{suffix} 5");
            var preferred = lab.Apply($"/BG /Default /BG2 {Keep} /UCR /Default /UCR2 {Keep}");
            var cleared = lab.Apply($"/BG{suffix} /Default /UCR{suffix} /Default");
            return set.BlackGeneration is not null && set.UndercolorRemoval is not null && ReferenceEquals(kept.BlackGeneration, set.BlackGeneration)
                && ReferenceEquals(kept.UndercolorRemoval, set.UndercolorRemoval) && preferred.BlackGeneration is not null
                && preferred.UndercolorRemoval is not null && cleared.BlackGeneration is null && cleared.UndercolorRemoval is null;
        });

    /// <summary>A soft mask records its group with its backdrop, transfer function and area, and /None removes it.</summary>
    [Test]
    public void SoftMasksKeepBackdropAndTransfer() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (luminosity, boxed, groupSpace) =>
        {
            using var lab = new StateLab();
            var group = lab.Group(boxed, groupSpace);
            var kind = luminosity ? "Luminosity" : "Alpha";
            var mask = lab.Parse($"<< /S /{kind} /BC [1 1 1] /TR {Invert} >>");
            mask.Set(PdfName(lab, GroupKey), PdfValue.FromStream(group));
            var state = lab.ApplyMask(mask);
            var soft = state.SoftMask;
            if (soft is null || soft.IsLuminosity != luminosity || soft.Backdrop.Red != byte.MaxValue || (soft.Transfer is not null) != luminosity)
            {
                return false;
            }

            var plain = lab.Parse($"<< /S /{kind} /TR /Identity >>");
            plain.Set(PdfName(lab, GroupKey), PdfValue.FromStream(group));
            var second = lab.ApplyMask(plain).SoftMask;
            var none = lab.Apply("/SMask /None").SoftMask;
            var damaged = lab.Apply("/SMask << /S /Alpha >>").SoftMask;
            return second is { Transfer: null } && second.Backdrop == HyperPdfLibrary.Drawing.PdfColor.Black && none is null && damaged is null;
        });

    /// <summary>A rendering change converts the current colours again, except while colour operators are locked.</summary>
    [Test]
    public void IntentChangesRerenderUnlockedColours() =>
        Gen.Bool.Sample(static locked =>
        {
            using var lab = new StateLab();
            lab.SetProfileColour();
            var before = lab.Interpreter.State.Fill;
            lab.Interpreter.ColorLocked = locked;
            var after = lab.Keep("/RI /Perceptual").Fill;
            return locked ? after == before : after.Space == before.Space;
        });

    /// <summary>Compares two numbers that were read from the same text.</summary>
    /// <param name="actual">The value read.</param>
    /// <param name="expected">The value expected.</param>
    /// <returns><see langword="true"/> when they agree.</returns>
    private static bool Near(float actual, float expected) => MathF.Abs(actual - expected) < float.Epsilon;

    /// <summary>Writes a PDF boolean.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The keyword.</returns>
    private static string Text(bool value) => value ? "true" : "false";

    /// <summary>Interns a name.</summary>
    /// <param name="lab">The document.</param>
    /// <param name="name">The spelling.</param>
    /// <returns>The name.</returns>
    private static PdfName PdfName(StateLab lab, string name) => lab.Document.Objects.Names.Intern(name);

    /// <summary>A document and interpreter that graphics state dictionaries are applied to.</summary>
    private sealed class StateLab : IDisposable
    {
        /// <summary>The device that records soft mask groups.</summary>
        private readonly DiscardingContentDevice _device = new();

        /// <summary>Initializes a new instance of the <see cref="StateLab"/> class.</summary>
        internal StateLab()
        {
            Document = ContentLab.OpenSkia();
            Interpreter = ContentInterpreter.Rent(new(Document), _device, 0, CancellationToken.None);
            Interpreter.State = new();
        }

        /// <summary>Gets the document.</summary>
        internal PdfDocument Document { get; }

        /// <summary>Gets the interpreter.</summary>
        internal ContentInterpreter Interpreter { get; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Interpreter.Dispose();
            _device.Dispose();
            Document.Dispose();
        }

        /// <summary>Parses a dictionary.</summary>
        /// <param name="text">The PDF syntax.</param>
        /// <returns>The dictionary.</returns>
        internal PdfDictionary Parse(string text)
        {
            var parser = new PdfParser(Encoding.ASCII.GetBytes(text), 0, Document.Objects, Document.Objects.Names);
            return parser.ParseValue().RequireDictionary();
        }

        /// <summary>Applies entries to a fresh copy of the current state, so wrong values show the defaults.</summary>
        /// <param name="entries">The dictionary entries.</param>
        /// <returns>The state after.</returns>
        internal GraphicsState Apply(string entries)
        {
            var previous = Interpreter.State;
            var fresh = new GraphicsState
            {
                Dash = previous.Dash,
                Font = previous.Font,
                FontSize = previous.FontSize,
                Halftone = previous.Halftone,
                Transfer = previous.Transfer,
                BlackGeneration = previous.BlackGeneration,
                UndercolorRemoval = previous.UndercolorRemoval,
                StrokeAdjustment = previous.StrokeAdjustment,
                OverprintMode = previous.OverprintMode,
                Flatness = previous.Flatness,
                Smoothness = previous.Smoothness,
                RenderingIntent = previous.RenderingIntent,
                BlackPointMode = previous.BlackPointMode,
                StrokeOverprint = previous.StrokeOverprint,
                FillOverprint = previous.FillOverprint,
            };
            Interpreter.State = fresh;
            return Keep(entries);
        }

        /// <summary>Applies entries to the current state.</summary>
        /// <param name="entries">The dictionary entries.</param>
        /// <returns>The state after.</returns>
        internal GraphicsState Keep(string entries)
        {
            ContentExtendedGraphics.ApplyExtGState(Interpreter, Parse($"<< {entries} >>"));
            return Interpreter.State;
        }

        /// <summary>Applies a soft mask dictionary.</summary>
        /// <param name="mask">The mask.</param>
        /// <returns>The state after.</returns>
        internal GraphicsState ApplyMask(PdfDictionary mask)
        {
            var dictionary = new PdfDictionary(Document.Objects);
            dictionary.Set(KnownName.SMask, PdfValue.FromDictionary(mask));
            ContentExtendedGraphics.ApplyExtGState(Interpreter, dictionary);
            return Interpreter.State;
        }

        /// <summary>Makes a calculator function.</summary>
        /// <param name="dictionary">The function dictionary.</param>
        /// <param name="code">The program.</param>
        /// <returns>The function stream.</returns>
        internal PdfStream Function(string dictionary, string code) => new(Parse(dictionary), Encoding.ASCII.GetBytes(code));

        /// <summary>Applies a /TR2 entry holding a function stream.</summary>
        /// <param name="function">The function.</param>
        /// <returns>The state after.</returns>
        internal GraphicsState ApplyTransfer(PdfStream function)
        {
            var dictionary = new PdfDictionary(Document.Objects);
            dictionary.Set(PdfName(this, "TR2"), PdfValue.FromStream(function));
            ContentExtendedGraphics.ApplyExtGState(Interpreter, dictionary);
            return Interpreter.State;
        }

        /// <summary>Makes a soft mask group form.</summary>
        /// <param name="boxed">Whether it has a bounding box.</param>
        /// <param name="space">Whether its group names a colour space.</param>
        /// <returns>The form.</returns>
        internal PdfStream Group(bool boxed, bool space)
        {
            var box = boxed ? "/BBox [0 0 10 10]" : string.Empty;
            var group = space ? "/Group << /S /Transparency /CS /DeviceRGB >>" : string.Empty;
            return new(Parse($"<< /Subtype /Form {box} {group} >>"), "0 0 5 5 re f"u8.ToArray());
        }

        /// <summary>Selects an ICC fill colour, whose conversion depends on the rendering intent.</summary>
        internal void SetProfileColour()
        {
            var space = BlackPointProfile();
            Interpreter.State.Fill = ColorState.Resolve(space, [1F, 0F, 0F, 0F]);
        }

        /// <summary>Makes a CMYK profile space.</summary>
        /// <returns>The space.</returns>
        private static PdfColorSpace BlackPointProfile() => ContentLab.CmykIntent().Map(PdfColorSpace.DeviceCmyk);
    }
}
