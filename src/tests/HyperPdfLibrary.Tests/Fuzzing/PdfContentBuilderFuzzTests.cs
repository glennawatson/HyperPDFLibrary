// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads the operator stream emitted by the content builder and checks each of its public output representations.</summary>
public sealed class PdfContentBuilderFuzzTests
{
    /// <summary>The entries of a form matrix.</summary>
    private const int MatrixEntries = 6;

    /// <summary>The text bytes are operands, never operators, even when they contain PDF delimiters or line breaks.</summary>
    [Test]
    public void TextOperatorsRemainDistinct() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (bytes, value) =>
        {
            using var content = default(PdfContentBuilder);
            content.Reserve(bytes.Length);
            content.BeginMarkedContent("Span"u8);
            content.BeginText();
            content.SetFont("Font A"u8, value);
            content.MoveText(value, 0);
            content.MoveTextAndSetLeading(0, value);
            content.SetTextMatrix(1, 0, 0, 1, value, value);
            content.NextLine();
            content.SetCharacterSpacing(value);
            content.SetWordSpacing(value);
            content.SetHorizontalScaling(value);
            content.SetLeading(value);
            content.SetTextRenderingMode(0);
            content.SetTextRise(value);
            content.ShowText(bytes);
            content.BeginTextArray();
            content.AddTextArrayString(bytes);
            content.AddTextArrayAdjustment(value);
            content.AddTextArrayString(bytes);
            content.EndTextArray();
            content.EndText();
            content.EndMarkedContent();
            content.BeginMarkedContent("Span"u8, "Props"u8);
            content.EndMarkedContent();
            content.BeginMarkedContent("Span"u8, value);
            content.EndMarkedContent();
            content.BeginMarkedContent("Span"u8, new(null), new());
            content.EndMarkedContent();
            const string Expected = "BMC BT Tf Td TD Tm T* Tc Tw Tz TL Tr Ts Tj TJ ET EMC BDC EMC BDC EMC BDC EMC";
            return HasOperators(content.WrittenSpan, Expected);
        });

    /// <summary>Each path, paint and graphics state instruction writes the operator promised by its API.</summary>
    [Test]
    public void PathsAndColorsUseTheExpectedOperators() =>
        Gen.Byte.Sample(static value =>
        {
            using var content = default(PdfContentBuilder);
            content.SaveState();
            content.Transform(1, 0, 0, 1, value, value);
            content.SetLineWidth(value);
            content.SetLineCap(1);
            content.SetLineJoin(0);
            content.SetMiterLimit(value + 1);
            content.SetDash([], 0);
            content.SetDash([1, value], 1);
            content.SetRenderingIntent("Perceptual"u8);
            content.SetFlatness(1);
            content.SetGraphicsState("G"u8);
            content.MoveTo(value, 0);
            content.LineTo(0, value);
            content.CurveTo(1, 0, value, 0, 0, value);
            content.CurveToFromCurrent(0, value, 1, 1);
            content.CurveToEnd(1, 0, value, 1);
            content.ClosePath();
            content.Rectangle(0, 0, value, value);
            content.Stroke();
            content.CloseAndStroke();
            content.Fill();
            content.FillEvenOdd();
            content.FillAndStroke();
            content.FillEvenOddAndStroke();
            content.CloseFillAndStroke();
            content.CloseFillEvenOddAndStroke();
            content.Clip();
            content.EndPath();
            content.ClipEvenOdd();
            content.EndPath();
            content.SetFillGray(0);
            content.SetStrokeGray(1);
            content.SetFillRgb(1, 0, 0);
            content.SetStrokeRgb(0, 1, 0);
            content.SetFillCmyk(0, 1, 1, 0);
            content.SetStrokeCmyk(1, 0, 1, 0);
            content.SetFillColorSpace("DeviceGray"u8);
            content.SetStrokeColorSpace("DeviceGray"u8);
            content.SetFillColor([1]);
            content.SetStrokeColor([0]);
            content.SetFillColorN([1]);
            content.SetStrokeColorN([0]);
            content.SetFillColorN([], "P1"u8);
            content.SetStrokeColorN([1], "P2"u8);
            content.DrawXObject("Form"u8);
            content.PaintShading("Sh"u8);
            content.RestoreState();
            const string Expected = "q cm w J j M d d ri i gs m l c v y h re S s f f* B B* b b* W n W* n g G rg RG k K cs CS sc SC scn SCN scn SCN Do sh Q";
            return HasOperators(content.WrittenSpan, Expected);
        });

    /// <summary>A form keeps both its bytes and its geometry after the builder is cleared or reused.</summary>
    [Test]
    public void FormsAndCopiesAreIndependentOfBuilderReuse() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, transform, resources) =>
        {
            using var content = default(PdfContentBuilder);
            var dictionary = resources ? new PdfDictionary(null) : null;
            var box = new PdfRectangle(0, 0, bytes.Length + 1, 1);
            content.WriteRaw(bytes);
            var form = transform ? content.ToFormXObject(null, box, [1, 0, 0, 1, 1, 0], dictionary) : content.ToFormXObject(null, box, dictionary);
            var writer = new ArrayBufferWriter<byte>();
            content.WriteTo(writer);
            var pooled = default(PooledBuffer);
            try
            {
                content.WriteTo(ref pooled);
                if (!pooled.WrittenSpan.SequenceEqual(bytes) || !writer.WrittenSpan.SequenceEqual(bytes) || !content.ToArray().AsSpan().SequenceEqual(bytes))
                {
                    return false;
                }

                content.Clear();
                return content.Length == 0 && form.DecodeToArray().AsSpan().SequenceEqual(bytes) && form.Dictionary.GetDictionary(KnownName.Resources) == dictionary
                    && form.Dictionary.ContainsKey(KnownName.Matrix) == transform && PdfRectangle.TryFromArray(form.Dictionary.GetArray(KnownName.BBox), out var saved) && saved == box;
            }
            finally
            {
                pooled.Dispose();
            }
        });

    /// <summary>A form takes no matrix or a six-entry one; any other length is refused.</summary>
    [Test]
    public void FormMatricesNeedSixEntries() =>
        Gen.Float[-1F, 1F].Array[0, MatrixEntries + MatrixEntries].Sample(static matrix =>
        {
            try
            {
                // An empty builder holds no pooled memory, so it needs no disposing.
                var form = default(PdfContentBuilder).ToFormXObject(null, new(0, 0, 1, 1), matrix, null);
                return (matrix.Length == 0 || matrix.Length == MatrixEntries) && form.Dictionary.ContainsKey(KnownName.Matrix) == (matrix.Length != 0);
            }
            catch (ArgumentException)
            {
                return matrix.Length != 0 && matrix.Length != MatrixEntries;
            }
        });

    /// <summary>Checks the sequence with the library's independent content reader.</summary>
    /// <param name="content">Bytes emitted by the writer.</param>
    /// <param name="spellings">Expected operator spellings in order.</param>
    /// <returns>Whether the reader found exactly the expected sequence.</returns>
    private static bool HasOperators(ReadOnlySpan<byte> content, string spellings)
    {
        Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
        var reader = new ContentReader(content, new(), operands);
        foreach (var spelling in spellings.Split(' '))
        {
            if (!reader.Next(out var op) || op != OperatorTable.Lookup(Encoding.ASCII.GetBytes(spelling)))
            {
                return false;
            }
        }

        return !reader.Next(out _);
    }
}
