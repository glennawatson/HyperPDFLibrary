// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks reading MathML into formulas, their linear text, and laying out every kind of formula part.</summary>
public sealed class PdfMathTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>A nesting deeper than formulas are read or laid out.</summary>
    private const int TooDeep = 70;

    /// <summary>The number of parts of the formula of operators.</summary>
    private const int OperatorFormulaParts = 6;

    /// <summary>MathML using every element the reader knows.</summary>
    private const string Everything = """
        <math><semantics><mrow>
        <mi>x</mi><mo>=</mo><mn>2</mn><mtext>if</mtext><ms>s</ms><mspace/>
        <mfrac><mi>a</mi><mi>b</mi></mfrac>
        <msup><mi>e</mi><mn>10</mn></msup>
        <msub><mi>y</mi><mn>1</mn></msub>
        <msubsup><mi>z</mi><mn>0</mn><mn>2</mn></msubsup>
        <msqrt><mi>p</mi><mo>+</mo><mi>q</mi></msqrt>
        <mroot><mi>r</mi><mn>3</mn></mroot>
        <mfenced><mi>u</mi></mfenced>
        <mfenced open="[" close="]"><mi>v</mi><mi>w</mi></mfenced>
        <none/><mprescripts/>
        </mrow><annotation>x</annotation><annotation-xml/></semantics></math>
        """;

    /// <summary>Every MathML element is read into the formula part it stands for, which reads as linear text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EveryElementIsRead()
    {
        var formula = PdfMath.FromMathML(Everything);

        await Assert.That(formula.Content.ToLinearText()).IsEqualTo("x=2ifs (a)/(b)e^(10)y_1z_0^2sqrt(p+q)root(3, r)(u)[vw]");
    }

    /// <summary>MathML that is missing a part, nested too deeply, or empty where it is read is handled.</summary>
    /// <param name="mathML">The MathML.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("<math><mfrac><mi>a</mi></mfrac></math>")]
    [Arguments("<math><msubsup><mi>a</mi><mi>b</mi></msubsup></math>")]
    public async Task MissingPartsAreRefused(string mathML) =>
        await Assert.That(() => PdfMath.FromMathML(mathML)).Throws<FormatException>();

    /// <summary>MathML nested deeper than the reader allows is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DeepNestingIsRefused()
    {
        var mathML = $"<math>{string.Concat(Enumerable.Repeat("<mrow><mi>a</mi>", TooDeep))}{string.Concat(Enumerable.Repeat("</mrow>", TooDeep))}</math>";

        await Assert.That(() => PdfMath.FromMathML(mathML)).Throws<FormatException>();
    }

    /// <summary>An empty semantics element reads as an empty row.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptySemanticsReadsAsNothing() =>
        await Assert.That(PdfMath.FromMathML("<math><semantics/></math>").Content.ToLinearText()).IsEmpty();

    /// <summary>Every kind of formula part is laid out and written in a tagged document.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EveryPartIsLaidOut()
    {
        var tall = new PdfMathFraction(new PdfMathFraction(PdfMathText.Number("1"), PdfMathText.Number("2")), PdfMathText.Number("3"));
        PdfMathNode[] parts =
        [
            PdfMath.FromMathML(Everything).Content,
            new PdfMathFenced(tall) { Open = string.Empty, Close = string.Empty },
            new PdfMathFenced(tall),
            Nested(TooDeep),
            new Unknown(),
        ];
        var creator = CompositionKit.CreateCreator(true);
        var paragraph = PdfParagraph.Of([new PdfRun("Then "), .. parts.Select(static p => new PdfMath(p))]);
        var composition = CompositionKit.Compose(creator, PageHeight, paragraph);

        var (_, report) = await CompositionKit.WriteAsync(creator, composition, null);
        var page = CompositionKit.Layout(composition).Pages[0];

        await Assert.That(report.Diagnostics).IsEmpty();
        await Assert.That(page.Commands.OfType<PathCommand>().Count()).IsGreaterThan(0);
        await Assert.That(page.Commands.OfType<TextCommand>().Count(static t => t.Text == "r")).IsEqualTo(1);
    }

    /// <summary>An operator leading a row, a tight one and a long one get the spacing they need.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OperatorsAreSpaced()
    {
        var formula = PdfMath.FromMathML("<math><mo>-</mo><mi>a</mi><mo>(</mo><mi>b</mi><mo>&lt;=</mo><mi>c</mi></math>");
        var creator = CompositionKit.CreateCreator(false);

        var page = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(formula))).Pages[0];

        await Assert.That(page.Commands.OfType<TextCommand>().Count()).IsEqualTo(OperatorFormulaParts);
    }

    /// <summary>A formula in text with no typeface is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FormulasWithoutATypefaceAreRefused()
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = new PdfStyleSheet();
        styles.Add(new(PdfStyleNames.Normal) { Character = new() { Size = PageHeight / OperatorFormulaParts } });
        var paragraph = PdfParagraph.Of(new PdfMath(PdfMathText.Identifier("x")));
        var composition = new PdfComposition(styles, [new PdfSection([paragraph]) { Setup = CompositionKit.CreateSetup(PageHeight) }]);

        await Assert.That(() => PdfComposer.Plan(creator, composition, null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Makes rows nested one in another.</summary>
    /// <param name="depth">How many rows deep.</param>
    /// <returns>The outer row.</returns>
    private static PdfMathNode Nested(int depth)
    {
        PdfMathNode node = PdfMathText.Identifier("n");
        for (var i = 0; i < depth; i++)
        {
            node = new PdfMathRow([node, PdfMathText.Operator("+")]);
        }

        return node;
    }

    /// <summary>A formula part the layout does not know, which takes no room.</summary>
    private sealed record Unknown : PdfMathNode
    {
        /// <inheritdoc/>
        public override string ToLinearText() => "?";
    }
}
