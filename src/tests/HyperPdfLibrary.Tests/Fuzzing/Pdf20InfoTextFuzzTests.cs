// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which PDF Info values can be expressed as XMP text and how they are reported.</summary>
public sealed class Pdf20InfoTextFuzzTests
{
    /// <summary>The maximum number of characters shown inside a quoted value.</summary>
    private const int MaximumShown = 40;

    /// <summary>The converter keeps scalar values distinct from compound objects and preserves invariant number formatting.</summary>
    [Test]
    public void ScalarTextIsInvariant() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(static (integer, flag) =>
        {
            var table = new PdfNameTable();
            var number = integer.ToString(CultureInfo.InvariantCulture);
            var bytes = Encoding.UTF8.GetBytes(number);
            return Reads(PdfValue.FromString(bytes), number) && Reads(PdfValue.FromName(table.Intern(bytes)), number)
                && Reads(PdfValue.FromInteger(integer), number) && Reads(PdfValue.FromReal(integer), number)
                && Reads(PdfValue.FromBoolean(flag), flag ? "true" : "false") && Reads(default, null)
                && !Pdf20InfoText.TryRead(table, PdfValue.FromArray(new(null)), out var compound) && compound is null;

            bool Reads(PdfValue value, string? expected) =>
                Pdf20InfoText.TryRead(table, value, out var found) && string.Equals(expected, found, StringComparison.Ordinal);
        });

    /// <summary>Only three trapped names are recognized; booleans from older files map to the corresponding name.</summary>
    [Test]
    public void TrappedNamesAreExact() =>
        Gen.Bool.Sample(static flag =>
        {
            var table = new PdfNameTable();
            foreach (var name in new[] { bool.TrueString, bool.FalseString, "Unknown", "true", "Other" })
            {
                var expected = name is "True" or "False" or "Unknown" ? name : null;
                if (Pdf20InfoText.ReadTrapped(table, PdfValue.FromName(table.Intern(Encoding.UTF8.GetBytes(name)))) != expected)
                {
                    return false;
                }
            }

            return Pdf20InfoText.ReadTrapped(table, PdfValue.FromBoolean(flag)) == flag.ToString()
                && Pdf20InfoText.ReadTrapped(table, default) is null;
        });

    /// <summary>Quoting trims outer whitespace without losing short values; lists preserve every entry and its order.</summary>
    [Test]
    public void ReportKeepsTextAndListOrder() =>
        Gen.String.Sample(static value =>
        {
            var text = value.Trim();
            var shown = text.Length > MaximumShown ? $"{text[..MaximumShown]}…" : text;
            return Pdf20InfoText.Quote(value) == $"\"{shown}\"" && Pdf20InfoText.Same($" {value}", $"{value}\n")
                && !Pdf20InfoText.Same(value, $"{value}X") && Pdf20InfoText.Join([value]) == value
                && Pdf20InfoText.Join(["A", "B", value]) == $"A, B and {value}";
        });
}
