// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A language identifiers and the different rules for digits in their subtags.</summary>
public sealed class PdfALanguageTagsFuzzTests
{
    /// <summary>The longest subtag permitted by either part.</summary>
    private const int MaxSubtag = 8;

    /// <summary>The first subtag contains only ASCII letters; later subtags can also contain digits after PDF/A-1.</summary>
    [Test]
    public void CharacterClassesAndSubtagLengthChooseTheRule() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick('a', 'Z', '3', '_', 'é')),
            FuzzShapes.Signed(shape.Pick(0, 1), MaxSubtag + 1),
            Gen.Const(shape.Pick(string.Empty, "en-", "-")))).Sample(static (character, length, prefix) =>
        {
            var tag = $"{prefix}{new string(character, length)}";
            var tagShape = length is > 0 and <= MaxSubtag && prefix != "-";
            var alpha = char.IsAsciiLetter(character);
            var laterDigit = char.IsAsciiDigit(character) && prefix == "en-";
            var legacy = tag.Length == 0 || (tagShape && alpha);
            var modern = tag.Length == 0 || (tagShape && (alpha || laterDigit));
            using var document = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(document, PdfALevel.PdfA2B, budget.Token);
            byte[] encoded = [.. Encoding.BigEndianUnicode.Preamble, .. Encoding.BigEndianUnicode.GetBytes(tag)];
            PdfALanguageTags.Check(context, encoded, "page language");
            return (context.FailureOf(PdfARule.LanguageTagPdfA1) is null) == legacy && (context.FailureOf(PdfARule.LanguageTagPdfA2) is null) == modern
                && AccessibilityLanguageTags.IsValid(tag) == (tag.Length > 0 && modern);
        });
}
