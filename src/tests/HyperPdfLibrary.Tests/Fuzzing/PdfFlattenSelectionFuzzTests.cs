// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which annotations flattening draws, keeps or removes over generated subtypes, flags and options.</summary>
public sealed class PdfFlattenSelectionFuzzTests
{
    /// <summary>The longest random subtype.</summary>
    private const int LongestWord = 8;

    /// <summary>The largest flag value, which covers every defined flag.</summary>
    private const int MostFlags = 1023;

    /// <summary>The markup subtypes.</summary>
    private static readonly string[] Markup =
    [
        "Text", "FreeText", "Line", "Square", "Circle", "Polygon", "PolyLine", "Highlight", "Underline", "Squiggly", "StrikeOut", "Caret", "Stamp", "Ink",
        "FileAttachment", "Sound", "Redact",
    ];

    /// <summary>The other subtypes the decision names or meets.</summary>
    private static readonly string[] Others = ["Link", "Popup", "Movie", "Screen", "Widget", "PrinterMark", "TrapNet", "Watermark", "3D"];

    /// <summary>Popups and out of scope annotations are untouched; otherwise the subtype and the flags decide.</summary>
    [Test]
    public void TheSubtypeAndFlagsDecide()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var store = document.Objects;
        FuzzShapes.Cycle(static shape => Gen.Select(
            Subtype(shape.Range(0, Markup.Length + Others.Length)),
            Gen.Const(shape.Pick(Enum.GetValues<PdfFlattenTargets>())),
            Gen.Const(shape.Pick(Enum.GetValues<PdfFlattenMode>())),
            Gen.Int[0, MostFlags])).Sample(
            (subtype, targets, mode, flags) =>
            {
                var annotation = new PdfDictionary(store);
                annotation.Set(KnownName.Subtype, PdfValue.FromName(store.Names.Intern(Encoding.ASCII.GetBytes(subtype))));
                annotation.Set(KnownName.F, PdfValue.FromInteger(flags));
                var decision = PdfFlattenSelection.Decide(PdfFlattenOptions.Default with { Targets = targets, Mode = mode }, annotation);
                return decision == Expected(subtype, (PdfAnnotationFlags)flags, targets, mode);
            },
            iter: FuzzInputs.CombinedCases,
            threads: 1);
    }

    /// <summary>Makes a markup subtype, another one the format defines, or any word for the index past them all.</summary>
    /// <param name="index">Which subtype.</param>
    /// <returns>The generator.</returns>
    private static Gen<string> Subtype(int index)
    {
        if (index < Markup.Length)
        {
            return Gen.Const(Markup[index]);
        }

        return index < Markup.Length + Others.Length
            ? Gen.Const(Others[index - Markup.Length])
            : Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => new string(letters));
    }

    /// <summary>States what flattening should decide.</summary>
    /// <param name="subtype">The subtype.</param>
    /// <param name="flags">The flags.</param>
    /// <param name="targets">What is being flattened.</param>
    /// <param name="mode">How it will be seen.</param>
    /// <returns>The decision.</returns>
    private static PdfFlattenDecision Expected(string subtype, PdfAnnotationFlags flags, PdfFlattenTargets targets, PdfFlattenMode mode)
    {
        if (subtype == "Popup" || !InScope(subtype, targets))
        {
            return PdfFlattenDecision.OutOfScope;
        }

        if (subtype is "TrapNet" or "PrinterMark")
        {
            return PdfFlattenDecision.Keep(PdfFlattenSkipReason.ProductionMark);
        }

        if (subtype == "Redact")
        {
            return PdfFlattenDecision.Keep(PdfFlattenSkipReason.RedactionNotApplied);
        }

        if (Hidden(flags, mode) is not { } reason)
        {
            return PdfFlattenDecision.Draw;
        }

        return subtype == "Widget" ? PdfFlattenDecision.Remove(reason) : PdfFlattenDecision.Keep(reason);
    }

    /// <summary>States whether a subtype is among what is being flattened.</summary>
    /// <param name="subtype">The subtype.</param>
    /// <param name="targets">What is being flattened.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool InScope(string subtype, PdfFlattenTargets targets) => targets switch
    {
        PdfFlattenTargets.WidgetsOnly => subtype == "Widget",
        PdfFlattenTargets.MarkupOnly => Markup.Contains(subtype),
        PdfFlattenTargets.WithoutLinks => subtype != "Link",
        _ => true,
    };

    /// <summary>States why an annotation is not seen.</summary>
    /// <param name="flags">The flags.</param>
    /// <param name="mode">How it will be seen.</param>
    /// <returns>The reason, or null when it is seen.</returns>
    private static PdfFlattenSkipReason? Hidden(PdfAnnotationFlags flags, PdfFlattenMode mode)
    {
        if ((flags & PdfAnnotationFlags.Hidden) != 0)
        {
            return PdfFlattenSkipReason.Hidden;
        }

        if (mode == PdfFlattenMode.Print)
        {
            return (flags & PdfAnnotationFlags.Print) != 0 ? null : PdfFlattenSkipReason.NotPrinted;
        }

        return (flags & PdfAnnotationFlags.NoView) != 0 ? PdfFlattenSkipReason.NotShown : null;
    }
}
