// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page references and operand order for each explicit destination fit.</summary>
public sealed class PdfDestinationWriterFuzzTests
{
    /// <summary>The two header entries of each destination.</summary>
    private const int Header = 2;

    /// <summary>Each fit writes only the coordinates it uses, preserving a missing coordinate as null.</summary>
    [Test]
    public void FitsWriteExactlyTheirOwnCoordinates() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, keep) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var page = PdfDocumentPages.GetPage(doc, 0).Id;
            foreach (var fit in Enum.GetValues<PdfDestinationFit>())
            {
                var destination = new PdfExplicitDestination(0, fit, offset, offset + 1, offset, offset - 1, keep ? null : 1);
                var array = PdfDestinationWriter.Create(doc, destination);
                var expected = Expected(destination);
                var value = PdfValue.FromArray(array);
                var action = PdfDestinationWriter.CreateGoTo(doc.Objects, value);
                if (array.GetRaw(0).AsReference() != page || array.GetName(1) != expected.Name || array.Count != Header + expected.Values.Length
                    || !action.IsName(KnownName.S, KnownName.GoTo) || action.GetRaw(KnownName.D) != value)
                {
                    return false;
                }

                for (var i = 0; i < expected.Values.Length; i++)
                {
                    var operand = array.GetRaw(i + Header);
                    if (expected.Values[i] is { } number ? !operand.IsNumber || Math.Abs(operand.AsNumber() - number) > 0 : !operand.IsNull)
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>No unsupported fit, absent rectangle coordinate or invalid page becomes a writable destination.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task IncompleteFitsCannotBeWritten() =>
        Gen.Select(Gen.Bool, Gen.Byte).SampleAsync(static async (negative, number) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var direct = PdfDocumentReader.Open(
                MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [<< /Type /Page /MediaBox [0 0 10 10] >>] /Count 1 >>"),
                null);
            var target = PdfExplicitDestination.FitPage(0);
            await Assert.That(() => PdfDestinationWriter.Create(direct, target)).Throws<ArgumentException>();
            await Assert.That(() => PdfDestinationWriter.Create(doc, target with { PageIndex = negative ? -1 : number + 1 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => PdfDestinationWriter.Create(doc, target with { Fit = (PdfDestinationFit)(-1) })).Throws<ArgumentOutOfRangeException>();
            var rect = target with { Fit = PdfDestinationFit.FitRectangle, Left = 0, Bottom = 0, Right = 1, Top = 1 };
            foreach (var incomplete in new[] { rect with { Left = null }, rect with { Bottom = null }, rect with { Right = null }, rect with { Top = null } })
            {
                await Assert.That(() => PdfDestinationWriter.Create(doc, incomplete)).Throws<ArgumentException>();
            }

            await Assert.That(() => PdfDestinationWriter.Create(doc, rect with { Left = negative ? float.NegativeInfinity : float.NaN })).Throws<ArgumentOutOfRangeException>();
        });

    /// <summary>Gives the fit name and numbers in the PDF destination syntax.</summary>
    /// <param name="target">The requested view.</param>
    /// <returns>The expected content following the page reference.</returns>
    private static Operands Expected(PdfExplicitDestination target) => target.Fit switch
    {
        PdfDestinationFit.Xyz => new(KnownName.XYZ, [target.Left, target.Top, target.Zoom]),
        PdfDestinationFit.Fit => new(KnownName.Fit, []),
        PdfDestinationFit.FitWidth => new(KnownName.FitH, [target.Top]),
        PdfDestinationFit.FitHeight => new(KnownName.FitV, [target.Left]),
        PdfDestinationFit.FitRectangle => new(KnownName.FitR, [target.Left, target.Bottom, target.Right, target.Top]),
        PdfDestinationFit.FitBounds => new(KnownName.FitB, []),
        PdfDestinationFit.FitBoundsWidth => new(KnownName.FitBH, [target.Top]),
        _ => new(KnownName.FitBV, [target.Left]),
    };

    /// <summary>The PDF operands describing a destination's view.</summary>
    /// <param name="Name">The fit name.</param>
    /// <param name="Values">The numbers, in PDF order.</param>
    private sealed record Operands(KnownName Name, float?[] Values);
}
