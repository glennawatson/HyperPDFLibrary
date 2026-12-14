// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Forms;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the fill and stroke operators by parsing the writer's output in the same name table.</summary>
public sealed class PdfPageContentPaintWriterFuzzTests
{
    /// <summary>The generated number of paint combinations.</summary>
    private const int Samples = 48;

    /// <summary>Device colours, named spaces and pattern components remain independent for stroking and filling.</summary>
    [Test]
    public void WritesParseBackAsTheSamePaint() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (stroke, patterned, full) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var page = PdfPageContentReader.Read(doc, 0);
                var names = doc.Objects.Names;
                var pattern = patterned ? names.Intern("P#1"u8) : default;
                var sample = full ? 1 : 0;
                PdfPaint[] paints =
                [
                    PdfPaint.FromGray(sample) with { Pattern = pattern },
                    PdfPaint.FromRgb(sample, 1, 0) with { Pattern = pattern },
                    PdfPaint.FromCmyk(0, 1, sample, 0) with { Pattern = pattern },
                    new(KnownName.DeviceGray, [sample, 1], pattern),
                    new(KnownName.DeviceRGB, [sample], pattern),
                    new(KnownName.DeviceCMYK, [sample], pattern),
                    new(names.Intern("Spot"u8), [sample], pattern),
                    new(names.Intern("Pattern"u8), [], pattern),
                ];
                var builder = default(PdfContentBuilder);
                try
                {
                    foreach (var paint in paints)
                    {
                        PdfPageContentPaintWriter.WritePaint(page, ref builder, paint, stroke);
                        builder.Rectangle(0, 0, 1, 1);
                        builder.FillAndStroke();
                    }

                    var parsed = new PdfPageContent(doc, page.Page, null, page.Resources, Matrix3x2.Identity, builder.ToArray(), 0);
                    PdfPageContentReader.Load(parsed, null, budget.Token);
                    for (var i = 0; i < paints.Length; i++)
                    {
                        var item = parsed.Objects[i];
                        var actual = stroke ? item.StrokePaint : item.FillPaint;
                        if (actual.ColorSpace != paints[i].ColorSpace || actual.Pattern != pattern || !actual.Components.AsSpan().SequenceEqual(paints[i].Components))
                        {
                            return false;
                        }
                    }

                    return parsed.Objects.Count == paints.Length;
                }
                finally
                {
                    builder.Dispose();
                }
            },
            iter: Samples);
}
