// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads generated MathML, complete and damaged, and typesets the formulas that are read.</summary>
public sealed class MathMLDocumentFuzzTests
{
    /// <summary>The longest tape a formula is built from.</summary>
    private const int TapeLength = 200;

    /// <summary>The number of formulas.</summary>
    private const int Samples = 2000;

    /// <summary>The page height.</summary>
    private const float PageHeight = 400F;

    /// <summary>How deeply elements are generated inside each other.</summary>
    private const int Depth = 4;

    /// <summary>The most children of an element, less one.</summary>
    private const int Children = 4;

    /// <summary>A depth past the reader's limit.</summary>
    private const int TooDeep = 70;

    /// <summary>The elements that hold other elements.</summary>
    private static readonly string[] Layouts =
    [
        "math", "mrow", "mfrac", "msup", "msub", "msubsup", "msqrt", "mroot", "mfenced", "semantics", "annotation", "annotation-xml", "none",
        "mprescripts", "mstyle", "mtable",
    ];

    /// <summary>The elements that hold text.</summary>
    private static readonly string[] Tokens = ["mi", "mn", "mo", "mtext", "ms", "mspace"];

    /// <summary>The text of tokens.</summary>
    private static readonly string[] Words = [string.Empty, " ", "x", "12", "+", "sin", "∑", "αβ", "a long run of words", "("];

    /// <summary>The attributes elements sometimes carry.</summary>
    private static readonly string[] Attributes = [" alttext=\"a formula\"", " open=\"[\"", " close=\"]\"", " open=\"\" close=\"\""];

    /// <summary>Text put into a formula to damage it.</summary>
    private static readonly string[] Damage = ["<", "</mrow>", "&", "<!DOCTYPE math>", "\u0001", "&x;"];

    /// <summary>A formula is typeset, or refused as badly formed.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void AFormulaIsTypesetOrRefused(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).Sample(
            tape =>
            {
                var choices = new Choices(tape);
                var source = CreateSource(choices);
                PdfMath formula;
                try
                {
                    formula = PdfMath.FromMathML(source);
                }
                catch (FormatException)
                {
                    return true;
                }

                var creator = CompositionKit.CreateCreator(choices.Flag());
                var composition = CompositionKit.Compose(creator, PageHeight, new PdfParagraph([formula]));
                var report = PdfComposer.Compose(creator, composition, null, cancellationToken);
                using var read = PdfDocumentReader.Open(creator.ToArray(), null);
                return read.PageCount == report.PageCount;
            },
            iter: Samples);

    /// <summary>Writes a formula, sometimes damaged or nested past the limit.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The MathML.</returns>
    private static string CreateSource(Choices choices)
    {
        var text = new StringBuilder();
        var wraps = choices.Rare() && choices.Rare() ? TooDeep : 0;
        for (var i = 0; i < wraps; i++)
        {
            _ = text.Append("<mrow>");
        }

        Append(choices, text, 0);
        for (var i = 0; i < wraps; i++)
        {
            _ = text.Append("</mrow>");
        }

        var source = text.ToString();
        return choices.Rare() ? source.Insert(choices.Next(source.Length), choices.Pick(Damage)) : source;
    }

    /// <summary>Appends an element.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="text">The formula.</param>
    /// <param name="depth">How deeply the element is nested.</param>
    private static void Append(Choices choices, StringBuilder text, int depth)
    {
        var token = depth >= Depth || choices.Flag();
        var name = choices.Pick(token ? Tokens : Layouts);
        _ = text.Append('<').Append(name);
        if (choices.Uncommon())
        {
            _ = text.Append(choices.Pick(Attributes));
        }

        _ = text.Append('>');
        if (token)
        {
            _ = text.Append(choices.Pick(Words));
        }
        else
        {
            var count = choices.Next(Children);
            for (var i = 0; i < count; i++)
            {
                Append(choices, text, depth + 1);
            }
        }

        _ = text.Append("</").Append(name).Append('>');
    }
}
