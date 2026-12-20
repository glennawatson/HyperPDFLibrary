// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random values written as PDF syntax read back the same, and random syntax never breaks the parser.</summary>
public sealed class SyntaxFuzzTests
{
    /// <summary>
    /// The largest error a written real may carry: the writer keeps six decimals, so rounding costs up to half of 1e-6, and a
    /// value exactly halfway, such as 0.0004745, lands a few binary units past that.
    /// </summary>
    private const double RealTolerance = 5.000_001e-7;

    /// <summary>The largest real magnitude the round trip uses; the writer keeps six decimals, so the range is what a page uses.</summary>
    private const double RealRange = 1e9;

    /// <summary>The first year the round trip uses: year 1 less a time zone offset falls before the first instant .NET holds.</summary>
    private const int FirstYear = 2;

    /// <summary>The last year the round trip uses: year 9999 plus a time zone offset falls past the last instant .NET holds.</summary>
    private const int LastYear = 9998;

    /// <summary>The largest time zone offset a PDF date carries, in minutes.</summary>
    private const int MaximumOffsetMinutes = 14 * 60;

    /// <summary>The days in the longest year.</summary>
    private const int YearDays = 366;

    /// <summary>The longest string in the string round trips.</summary>
    private const int MaximumStringBytes = 512;

    /// <summary>The longest name: the PDF limit on name length.</summary>
    private const int MaximumNameBytes = 127;

    /// <summary>The weight of shaped inputs against random bytes.</summary>
    private const int ShapedWeight = 3;

    /// <summary>The longest date-like and number-like input.</summary>
    private const int MaximumLexemeLength = 48;

    /// <summary>The longest Latin-1 text in the text string round trip.</summary>
    private const int MaximumLatin1Length = 8;

    /// <summary>The weight of the byte order mark letters in the Latin-1 text.</summary>
    private const int MarkLetterWeight = 2;

    /// <summary>Gets text that looks like a PDF date with damage: digits, signs, apostrophes and a D: prefix.</summary>
    private static Gen<byte[]> DateLike { get; } = Gen.Char["D:0123456789+-Z' "].Array[0, MaximumLexemeLength].Select(Encoding.ASCII.GetBytes);

    /// <summary>Gets text that looks like a PDF number with damage.</summary>
    private static Gen<byte[]> NumberLike { get; } = Gen.Char["0123456789+-.eE"].Array[0, MaximumLexemeLength].Select(Encoding.ASCII.GetBytes);

    /// <summary>Gets short text from the Latin-1 letters PDFDocEncoding shares, weighted to the byte order mark letters þ, ÿ, ï, » and ¿.</summary>
    private static Gen<string> Latin1Text { get; } =
        Gen.Frequency((1, Gen.Char[' ', '~']), (1, Gen.Char['¡', 'ÿ']), (MarkLetterWeight, Gen.Char["þÿï»¿"]))
            .Array[0, MaximumLatin1Length]
            .Select(static characters => new string(characters));

    /// <summary>Any string written in the shorter of its two forms parses back to the same bytes.</summary>
    [Test]
    public void StringsRoundTrip() =>
        Gen.Byte.Array[0, MaximumStringBytes].Sample(static bytes =>
        {
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteString(ref output, bytes), new());
            return parsed.Kind == PdfKind.String && parsed.AsStringBytes().SequenceEqual(bytes);
        });

    /// <summary>Any literal string, escapes and all, parses back to the same bytes.</summary>
    [Test]
    public void LiteralStringsRoundTrip() =>
        Gen.Byte.Array[0, MaximumStringBytes].Sample(static bytes =>
        {
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteLiteralString(ref output, bytes), new());
            return parsed.Kind == PdfKind.String && parsed.AsStringBytes().SequenceEqual(bytes);
        });

    /// <summary>Any name without a zero byte, escaped where it must be, parses back to the same spelling.</summary>
    [Test]
    public void NamesRoundTrip() =>
        Gen.Byte[1, byte.MaxValue].Array[1, MaximumNameBytes].Sample(static spelling =>
        {
            var names = new PdfNameTable();
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteName(ref output, spelling), names);
            return parsed.Kind == PdfKind.Name && names.GetSpelling(parsed.AsName()).SequenceEqual(spelling);
        });

    /// <summary>Any integer parses back to itself. The parser keeps a magnitude up to <see cref="long.MaxValue"/>, so <see cref="long.MinValue"/> is left out.</summary>
    [Test]
    public void IntegersRoundTrip() =>
        Gen.Long[long.MinValue + 1, long.MaxValue].Sample(static number =>
        {
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteInteger(ref output, number), new());
            return parsed.Kind == PdfKind.Integer && parsed.AsInteger() == number;
        });

    /// <summary>Any finite real in a page's range parses back to within the six decimals the writer keeps.</summary>
    [Test]
    public void RealsRoundTrip() =>
        Gen.Double[-RealRange, RealRange].Sample(static number =>
        {
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteNumber(ref output, number), new());
            return parsed.IsNumber && Math.Abs(parsed.AsNumber() - number) <= Math.Max(RealTolerance, Math.Abs(number) * RealTolerance);
        });

    /// <summary>A reference to any object number the parser accepts parses back to the same object number and generation.</summary>
    [Test]
    public void ReferencesRoundTrip() =>
        Gen.Select(Gen.Int[1, PdfLimits.MaxObjectNumber], Gen.Int[0, ushort.MaxValue]).Sample(static (number, generation) =>
        {
            var parsed = ParseWritten((ref output) => PdfSyntax.WriteReference(ref output, number, generation), new());
            return parsed.AsReference() == new PdfObjectId(number, generation);
        });

    /// <summary>Random bytes and token soup parse into values or fail with a <see cref="PdfException"/>, and every value moves the parser on.</summary>
    [Test]
    public void ParserSurvivesAnyInput() =>
        FuzzInputs.BytesOrSyntax.Sample(static bytes => FuzzInputs.RunAllowingRejection(() => ParseAll(bytes)));

    /// <summary>Text encoded for a PDF text string decodes to the same text, in both the UTF-16 and UTF-8 forms.</summary>
    [Test]
    public void TextStringsRoundTrip() =>
        Gen.Select(Gen.Frequency((1, Gen.String), (1, Latin1Text)), Gen.Bool)
            .Sample(static (text, allowUtf8) => PdfText.Decode(PdfText.Encode(text, allowUtf8)) == ReplaceLoneSurrogates(text));

    /// <summary>Any bytes decode as a text string without throwing, and the decoded length matches the length the decoder predicts.</summary>
    [Test]
    public void TextDecodingSurvivesAnyInput() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var text = PdfText.Decode(bytes);
            var characters = new char[PdfText.GetDecodedLength(bytes)];
            var written = PdfText.Decode(bytes, characters);
            return characters.AsSpan(0, written).SequenceEqual(text);
        });

    /// <summary>Any date and offset in a PDF date's range formats and parses back to the same instant, to the second.</summary>
    [Test]
    public void DatesRoundTrip() =>
        Gen.Select(Gen.Int[FirstYear, LastYear], Gen.Long[0, TimeSpan.TicksPerDay * YearDays], Gen.Int[-MaximumOffsetMinutes, MaximumOffsetMinutes]).Sample(static (year, ticks, offsetMinutes) =>
        {
            var offset = TimeSpan.FromMinutes(offsetMinutes);
            var start = new DateTimeOffset(year, 1, 1, 0, 0, 0, offset);
            var limit = new DateTimeOffset(LastYear, 12, 31, 23, 59, 59, offset);
            var date = start.AddTicks(Math.Min(ticks, (limit - start).Ticks));
            date = date.AddTicks(-(date.Ticks % TimeSpan.TicksPerSecond));
            var buffer = new byte[PdfDate.MaxFormattedLength];
            var written = PdfDate.Format(date, buffer);
            return PdfDate.Parse(buffer.AsSpan(0, written)) == date;
        });

    /// <summary>Any bytes parse as a date or give no date, without throwing.</summary>
    [Test]
    public void DateParsingSurvivesAnyInput() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (ShapedWeight, DateLike)).Sample(static bytes => _ = PdfDate.Parse(bytes));

    /// <summary>Any number lexeme parses or is refused without throwing, and the two parsers agree on what is a number.</summary>
    [Test]
    public void NumberParsingSurvivesAnyInput() =>
        Gen.Frequency((1, Gen.Byte.Array[0, MaximumLexemeLength]), (ShapedWeight, NumberLike)).Sample(static bytes =>
            PdfNumber.TryParse(bytes, out _) == PdfNumber.TryParseSingle(bytes, out _));

    /// <summary>Parses values until the input runs out, and fails if a value leaves the parser where it was.</summary>
    /// <param name="bytes">The input.</param>
    /// <exception cref="InvalidOperationException">A value left the parser where it was.</exception>
    private static void ParseAll(byte[] bytes)
    {
        var parser = new PdfParser(bytes, 0, null, new());
        while (!parser.ReachedEnd)
        {
            var before = parser.Position;
            _ = parser.ParseValue();
            if (parser.Position <= before && !parser.ReachedEnd)
            {
                throw new InvalidOperationException($"The parser stayed at {before}.");
            }
        }
    }

    /// <summary>Replaces lone surrogates, which no text string encoding can carry, with U+FFFD as the encoders do.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with each lone surrogate replaced.</returns>
    private static string ReplaceLoneSurrogates(string text)
    {
        var characters = text.ToCharArray();
        for (var i = 0; i < characters.Length; i++)
        {
            if (char.IsHighSurrogate(characters[i]) && i + 1 < characters.Length && char.IsLowSurrogate(characters[i + 1]))
            {
                i++;
                continue;
            }

            if (char.IsSurrogate(characters[i]))
            {
                characters[i] = '\uFFFD';
            }
        }

        return new(characters);
    }

    /// <summary>Writes one value and parses it back.</summary>
    /// <param name="write">Writes the value.</param>
    /// <param name="names">The name table the parser interns into.</param>
    /// <returns>The parsed value.</returns>
    private static PdfValue ParseWritten(WriteValue write, PdfNameTable names)
    {
        var output = default(PooledBuffer);
        try
        {
            write(ref output);
            output.WriteByte((byte)' ');
            var parser = new PdfParser(output.ToArray(), 0, null, names);
            return parser.ParseValue();
        }
        finally
        {
            output.Dispose();
        }
    }
}
