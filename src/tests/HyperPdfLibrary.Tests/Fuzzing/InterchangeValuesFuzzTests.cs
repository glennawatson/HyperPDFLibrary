// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the interchange text conventions independently of the annotation dictionaries that carry them.</summary>
public sealed class InterchangeValuesFuzzTests
{
    /// <summary>A text length within the date character limit but too long when encoded using three bytes per character.</summary>
    private const int WideDateLength = 30;

    /// <summary>Border style letters and names share a case-insensitive reader, but unknown styles are not invented.</summary>
    [Test]
    public void StylesMapBackToTheirPdfLetters() =>
        Gen.OneOf("S", "D", "B", "I", "U").Sample(static letter =>
        {
            var name = InterchangeValues.FormatStyle(letter)!;
            return InterchangeValues.ParseStyle(name.ToUpperInvariant()) == letter && InterchangeValues.ParseStyle(letter.ToLowerInvariant()) == letter
                && InterchangeValues.ParseStyle("other") is null && InterchangeValues.FormatStyle("other") is null
                && InterchangeValues.ParseFlags("  ") == PdfAnnotationFlags.None;
        });

    /// <summary>Formatted lists retain every formatted number, including the largest finite coordinates.</summary>
    [Test]
    public void CoordinatesKeepOrderAndSkipUnreadableEntries() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, negative) =>
        {
            const int Limit = 2;
            var extreme = negative ? float.MinValue : float.MaxValue;
            float[] values = [extreme, suffix, extreme, -extreme, extreme];
            var expected = values.Select(InterchangeValues.FormatNumber).ToArray();
            var text = InterchangeValues.FormatList(values, ',', ';');
            var list = string.Create(CultureInfo.InvariantCulture, $"junk,{suffix};;; 1, extra, -1");
            return text.Split(',', ';').SequenceEqual(expected) && InterchangeValues.FormatList([extreme], ',') == expected[0]
                && InterchangeValues.ParseList(list).AsSpan().SequenceEqual([suffix, 1, -1])
                && InterchangeValues.ParseList(list, Limit).AsSpan().SequenceEqual([suffix, 1])
                && InterchangeValues.ParseList(null).Length == 0 && InterchangeValues.FormatList([], ',').Length == 0;
        });

    /// <summary>Dates, flags and booleans survive a text round trip. Text that cannot fit the date format produces no date.</summary>
    [Test]
    public void ScalarValuesRoundTrip() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, truth) =>
        {
            var date = DateTimeOffset.UnixEpoch.AddDays(suffix);
            var flags = (PdfAnnotationFlags)suffix | PdfAnnotationFlags.LockedContents;
            var plain = $"Note{suffix} 🐈";
            return InterchangeValues.ParseDate(InterchangeValues.FormatDate(date)) == date && InterchangeValues.ParseDate(new('猫', WideDateLength)) is null
                && InterchangeValues.ParseDate(new('z', byte.MaxValue)) is null && InterchangeValues.ParseDate(null) is null
                && InterchangeValues.ParseFlags(InterchangeValues.FormatFlags(flags)) == flags && InterchangeValues.ParseFlags("unknown") == PdfAnnotationFlags.None
                && InterchangeValues.ParseBoolean(InterchangeValues.FormatBoolean(truth)) == truth && InterchangeValues.ParseBoolean(null) is null
                && InterchangeValues.ParseBoolean(truth ? " 1 " : " 0 ") == truth && InterchangeValues.ParseBoolean(truth ? " TRUE " : " false ") == truth
                && InterchangeValues.ParseBoolean("maybe") is null && ReferenceEquals(InterchangeValues.MakeXmlSafe(plain), plain)
                && InterchangeValues.MakeXmlSafe($"\0{plain}\ud800") == plain && InterchangeValues.MakeXmlSafe($"{plain}\udfff!") == $"{plain}!";
        });
}
