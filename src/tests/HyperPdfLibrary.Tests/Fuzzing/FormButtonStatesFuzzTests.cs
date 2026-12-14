// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when button exports fit directly in a PDF name and when the option array is required.</summary>
public sealed class FormButtonStatesFuzzTests
{
    /// <summary>Letters, digits and the four marks a name needs no escape for are plain; other punctuation is not.</summary>
    [Test]
    public void EachMarkIsJudged() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick("a", "7", "_", "-", ".", "+", "/", " ", "#", "(")))
            .Sample(static text => FormButtonStates.IsPlainName(text) == "a7_-.+".Contains(text, StringComparison.Ordinal));

    /// <summary>Names are unique, are not the reserved off state, and fit within the name length limit.</summary>
    [Test]
    public void OnlyPlainDistinctNamesAreTheirOwnStates() =>
        Gen.Select(Gen.Char, Gen.Byte).Sample(static (character, index) =>
        {
            var text = character.ToString();
            var plain = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-.+".Contains(character);
            if (FormButtonStates.IsPlainName(text) != plain
                || FormButtonStates.IsPlainName("Off")
                || FormButtonStates.IsPlainName(string.Empty)
                || FormButtonStates.IsPlainName(new('A', PdfLimits.MaxNameLength + 1))
                || !FormButtonStates.IsPlainName(new('A', PdfLimits.MaxNameLength)))
            {
                return false;
            }

            var fallback = FormButtonStates.DefaultExport(index);
            var unique = FormButtonStates.Plan([fallback, text]);
            var repeated = FormButtonStates.Plan([text, text]);
            return fallback == string.Create(CultureInfo.InvariantCulture, $"Choice{index + 1}")
                && unique.UsesOptions != plain
                && unique.States.SequenceEqual(plain ? [fallback, text] : new[] { "0", "1" })
                && unique.Exports.SequenceEqual([fallback, text])
                && repeated.UsesOptions && repeated.States.SequenceEqual(["0", "1"]);
        });
}
