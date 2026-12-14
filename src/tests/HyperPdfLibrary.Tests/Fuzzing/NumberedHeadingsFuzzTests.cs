// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that heading names preserve decimal levels larger than machine integers.</summary>
public sealed class NumberedHeadingsFuzzTests
{
    /// <summary>A carry through nines increments exactly one digit. It cannot skip, retain a trailing digit or change the prefix.</summary>
    [Test]
    public void CarryRequiresTheExactDecimalSuccessor() =>
        Gen.Int[1, FuzzInputs.MaximumTokens].Sample(static length =>
        {
            var nines = new string('9', length);
            var zeroes = new string('0', length);
            var previous = $"H{nines}";
            var successor = $"H1{zeroes}";
            var prefixed = $"H11{nines}";
            var nextPrefixed = $"H12{zeroes}";
            return !NumberedHeadings.SkipsLevel(previous, successor) && NumberedHeadings.SkipsLevel(previous, $"{successor}0")
                && NumberedHeadings.SkipsLevel(previous, $"H2{zeroes}") && NumberedHeadings.SkipsLevel(previous, $"{successor[..^1]}1")
                && !NumberedHeadings.SkipsLevel(prefixed, nextPrefixed) && NumberedHeadings.SkipsLevel(prefixed, $"{nextPrefixed}0")
                && NumberedHeadings.SkipsLevel(prefixed, $"H22{zeroes}") && NumberedHeadings.SkipsLevel(prefixed, $"H13{zeroes}")
                && NumberedHeadings.SkipsLevel(prefixed, $"{nextPrefixed[..^1]}1");
        });

    /// <summary>Decimal summation supplies an independent oracle across runs of nines, long common prefixes and different lengths.</summary>
    [Test]
    public void SkipsAreComparedWithoutSaturating() =>
        Gen.Select(Gen.OneOf("1", "9", "19", "99", "1099", "2147483647", "99999999999999999999"), Gen.Int[-FuzzInputs.MaximumTokens, FuzzInputs.MaximumTokens], Gen.Bool)
            .Sample(
                static (digits, distance, first) =>
                {
                    var previous = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
                    var next = BigInteger.Max(1, previous + distance);
                    var current = string.Create(CultureInfo.InvariantCulture, $"H{next}");
                    return NumberedHeadings.SkipsLevel(first ? string.Empty : $"H{digits}", current) == (first ? next != 1 : next > previous + 1)
                        && NumberedHeadings.IsName(current) && NumberedHeadings.IsName(Encoding.UTF8.GetBytes(current));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>An ordinary tag, an unnumbered heading and a title carry no decimal heading digits.</summary>
    [Test]
    public void UnnumberedRolesHaveNoHeadingDigits() =>
        Gen.Select(Gen.OneOf(PdfStructureType.Document, PdfStructureType.Heading, PdfStructureType.Title, PdfStructureType.Table), Gen.Enum<PdfNoteType>()).Sample(static (type, note) =>
        {
            var element = WtpdfTableScanFuzzTests.Element(type.ToString());
            element.Type = type;
            element.SetNoteType(note);
            return element.HeadingLevelDigits.IsEmpty && element.NoteType == note && element.HeadingLevel == (type is PdfStructureType.Heading or PdfStructureType.Title ? 1 : 0);
        });

    /// <summary>A mapped PDF 1.7 heading retains its extended raw level. A PDF 2.0 numbered heading takes its mapped name.</summary>
    [Test]
    public void ExactDigitsAndSaturatedLevelsAgree() =>
        Gen.Select(Gen.OneOf("H7", "H12", "H2147483647", "H2147483648", "H99999999999999"), Gen.OneOf("unqualified", "legacy", "modern"), Gen.Bool)
            .Sample(
                static (extended, space, numbered) =>
                {
                    var element = WtpdfTableScanFuzzTests.Element(numbered ? extended : "H1");
                    element.RawType = extended;
                    element.Namespace = space switch { "legacy" => PdfStructureTypes.Pdf17Uri, "modern" => PdfStructureTypes.Pdf20Namespace, _ => null };
                    element.Type = numbered ? PdfStructureType.NumberedHeading : PdfStructureType.Heading1;
                    var name = !numbered && space == "modern" ? "H1" : extended;
                    var expected = int.TryParse(name.AsSpan(1), CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;
                    return element.HeadingLevel == expected && element.HeadingLevelDigits.SequenceEqual(name.AsSpan(1));
                },
                iter: FuzzInputs.CombinedCases);
}
