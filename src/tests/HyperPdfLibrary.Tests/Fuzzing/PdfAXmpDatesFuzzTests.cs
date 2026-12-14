// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares XMP and PDF dates against the same generated instant, including offsets and partial fields.</summary>
public sealed class PdfAXmpDatesFuzzTests
{
    /// <summary>The largest whole-hour UTC offset supported by DateTimeOffset.</summary>
    private const int MaximumOffset = 14;

    /// <summary>The number of generated years on either side of the base date.</summary>
    private const int YearRange = 50;

    /// <summary>The last day that exists in every month.</summary>
    private const int CommonDays = 28;

    /// <summary>The number of months in a year.</summary>
    private const int Months = 12;

    /// <summary>The year from which generated dates are measured.</summary>
    private const int BaseYear = 2000;

    /// <summary>Omitted clock fields default to midnight; malformed fields do not produce an instant.</summary>
    /// <param name="suffix">The fields following the PDF year.</param>
    /// <param name="valid">Whether an instant can be read.</param>
    [Test]
    [Arguments("", true)]
    [Arguments("01", true)]
    [Arguments("0101", true)]
    [Arguments("0101000000Z", true)]
    [Arguments("0101000000Z00'00'", true)]
    [Arguments("0101000000Z01'00'", false)]
    [Arguments("0101000000Z00'01'", false)]
    [Arguments("0101000000+20'00'", false)]
    [Arguments("0101000000+00:01", false)]
    [Arguments("0101000000+00'00001", false)]
    [Arguments("0", false)]
    [Arguments("010", false)]
    public void PdfDatePrecisionAndZoneFields(string suffix, bool valid) =>
        Gen.Int[-YearRange, YearRange].Sample(offset =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"D:{BaseYear + offset}{suffix}");
            return PdfAXmpDates.ParsePdfDate(text).HasValue == valid;
        });

    /// <summary>An omitted XMP time zone uses local time, while a year outside the representable date range has no instant.</summary>
    [Test]
    public void LocalDatesUseTheLocalOffset() =>
        Gen.Int[-YearRange, YearRange].Sample(static offset =>
        {
            var wall = new DateTime(BaseYear + offset, 1, 1, 1, 1, 1, DateTimeKind.Unspecified);
            var text = wall.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
            return PdfAXmpDates.TryParse(text, out var date) && PdfAXmpDates.Instant(date) == new DateTimeOffset(wall)
                && PdfAXmpDates.TryParse(string.Empty, out var empty) && PdfAXmpDates.Instant(empty) is null
                && !PdfAXmpDates.IsDate($"x{text}") && PdfAXmpDates.IsDate($"-{text}")
                && PdfAXmpDates.ParsePdfDate("D:0000") is null;
        });

    /// <summary>Out-of-range month fields are capped at December by the lenient XMP reader.</summary>
    [Test]
    public void OversizedMonthsAreCapped() =>
        Gen.Int[Months + 1, byte.MaxValue].Sample(static month =>
            PdfAXmpDates.TryParse(string.Create(CultureInfo.InvariantCulture, $"{BaseYear}-{month}"), out var parsed) && parsed.Month == Months);

    /// <summary>The same wall time and offset have the same instant in the Info dictionary and XMP.</summary>
    [Test]
    public void PdfAndXmpAgreeOnTheInstant() =>
        Gen.Select(Gen.Int[-YearRange, YearRange], Gen.Int[1, Months], Gen.Int[1, CommonDays], Gen.Int[-MaximumOffset, MaximumOffset]).Sample(static (year, month, day, hours) =>
        {
            var instant = new DateTimeOffset(BaseYear + year, month, day, 1, 1, 1, TimeSpan.FromHours(hours));
            var xmp = instant.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
            var pdf = instant.ToString("'D:'yyyyMMddHHmmsszzz", CultureInfo.InvariantCulture);
            pdf = string.Concat(pdf.AsSpan(0, pdf.LastIndexOf(':')), "'", pdf.AsSpan(pdf.LastIndexOf(':') + 1), "'");
            return PdfAXmpDates.TryParse(xmp, out var parsed) && PdfAXmpDates.Instant(parsed) == instant
                && PdfAXmpDates.ParsePdfDate(pdf) == instant;
        });

    /// <summary>Removing or corrupting any required digit makes the PDF date unreadable without throwing.</summary>
    [Test]
    public void NondigitsInvalidateThePdfField() =>
        Gen.Char['A', 'Z'].Sample(static letter =>
        {
            const string valid = "D:20241118151413-05'30'";
            for (var at = 0; at < valid.Length; at++)
            {
                if (char.IsAsciiDigit(valid[at]) && PdfAXmpDates.ParsePdfDate(string.Concat(valid.AsSpan(0, at), letter.ToString(), valid.AsSpan(at + 1))) is not null)
                {
                    return false;
                }
            }

            return PdfAXmpDates.ParsePdfDate(null) is null && PdfAXmpDates.ParsePdfDate($"{valid}'") is null;
        });

    /// <summary>Changing the year does not change which precision an XMP date allows.</summary>
    /// <param name="suffix">The fields after the year.</param>
    /// <param name="valid">Whether these fields can be read.</param>
    [Test]
    [Arguments("", true)]
    [Arguments("-02", true)]
    [Arguments("-02-03", true)]
    [Arguments("-02-03T01", true)]
    [Arguments("-02-03T01:02Z", true)]
    [Arguments("-02-03T01:02:03.0000000000", true)]
    [Arguments("-02-03T01:02:03.1+05", true)]
    [Arguments("-x", false)]
    [Arguments("-02-x", false)]
    [Arguments("-02-03Tx", false)]
    [Arguments("-02-03T01x", false)]
    [Arguments("-02-03T01:x", false)]
    [Arguments("-02-03T01:02:x", false)]
    [Arguments("-02-03T01:02:03.x", false)]
    [Arguments("-02-03T01:02:03+x", false)]
    [Arguments("-02-03T01:02:03+01:x", false)]
    [Arguments("-02-03T01:02:03Zx", false)]
    public void SuffixDeterminesValidPrecision(string suffix, bool valid) =>
        Gen.Int[-YearRange, YearRange].Sample(offset => PdfAXmpDates.IsDate(string.Create(CultureInfo.InvariantCulture, $"{BaseYear + offset}{suffix}")) == valid);
}
