// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks MathML parsing and formula layout against a separately constructed expression tree.</summary>
public sealed class PdfMathFuzzTests
{
    /// <summary>The number of full expression layouts.</summary>
    private const int Samples = 12;

    /// <summary>Text, scripts, roots and fences have the same reading order before and after parsing.</summary>
    [Test]
    public void ParsedExpressionMatchesItsModel() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(CheckExpression, iter: Samples);

    /// <summary>Malformed markup and missing required operands do not make a partial expression.</summary>
    [Test]
    public void IncompleteExpressionsAreRejected() =>
        Gen.Select(Gen.OneOf("mfrac", "mroot", "msub", "msup", "msubsup"), Gen.Bool).Sample(static (name, close) =>
        {
            try
            {
                _ = PdfMath.FromMathML($"<math><{name}><mi>x</mi></{name}>{(close ? "</math>" : string.Empty)}");
                return false;
            }
            catch (FormatException)
            {
                return true;
            }
        });

    /// <summary>Builds the same expression from MathML and from typed components.</summary>
    /// <param name="value">A generated numeric literal.</param>
    /// <param name="index">Whether the radical has an index.</param>
    /// <param name="fence">Whether the fence characters are explicit.</param>
    /// <returns>Whether the expression and laid-out operands match the model.</returns>
    private static bool CheckExpression(byte value, bool index, bool fence)
    {
        var literal = value.ToString(CultureInfo.InvariantCulture);
        var number = PdfMathText.Number(literal);
        var x = PdfMathText.Identifier("x");
        var fraction = new PdfMathFraction(x, number);
        var fractionXml = $"<mfrac><mi> x </mi><mn>{literal}</mn></mfrac>";
        var radical = new PdfMathRoot(fraction) { Index = index ? number : null };
        var rootXml = index ? $"<mroot>{fractionXml}<mn>{literal}</mn></mroot>" : $"<msqrt>{fractionXml}</msqrt>";
        var fenced = new PdfMathFenced(radical) { Open = fence ? "[" : "(", Close = fence ? "]" : ")" };
        var scripts = new PdfMathScripts(x) { Subscript = number, Superscript = number };
        var attrs = fence ? " open='[' close=']'" : string.Empty;
        var xml = $"<math alttext='formula'><semantics><mrow><mfenced{attrs}>{rootXml}</mfenced><mo>+</mo><msubsup><mi>x</mi><mn>{literal}</mn><mn>{literal}</mn></msubsup></mrow>"
            + "<annotation>ignored</annotation></semantics></math>";
        var parsed = PdfMath.FromMathML(xml);
        var expected = new PdfMathRow([fenced, PdfMathText.Operator("+"), scripts]);
        var creator = CompositionKit.CreateCreator(false);
        var layout = CompositionKit.Layout(CompositionKit.Compose(creator, CompositionKit.PageWidth, PdfParagraph.Of(parsed)));
        var page = layout.Pages.Single();
        return parsed.AlternativeText == "formula" && parsed.GetText() == expected.ToLinearText() && page.Commands.OfType<PathCommand>().Any()
            && page.Commands.OfType<TextCommand>().Any(piece => piece.Text == literal);
    }
}
