// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the language hint against scripts that can be distinguished without a dictionary.</summary>
public sealed class LanguageGuesserFuzzTests
{
    /// <summary>The shortest letter run that can establish a language.</summary>
    private const int MinLetters = 12;

    /// <summary>Punctuation does not count toward the minimum and cannot outweigh a script.</summary>
    /// <param name="letter">A letter from the script.</param>
    /// <param name="code">Its primary language subtag.</param>
    [Test]
    [Arguments('か', "ja")]
    [Arguments('漢', "zh")]
    [Arguments('한', "ko")]
    [Arguments('δ', "el")]
    [Arguments('я', "ru")]
    [Arguments('ש', "he")]
    [Arguments('ض', "ar")]
    [Arguments('द', "hi")]
    [Arguments('ก', "th")]
    public void ScriptNeedsEnoughLetters(char letter, string code) =>
        Gen.Byte.Sample(n => LanguageGuesser.Guess($"...{new string(letter, n)}!?") == (n >= MinLetters ? code : null));

    /// <summary>Han mixed with kana identifies Japanese; equal parts Greek, Hebrew and Latin identify no language.</summary>
    [Test]
    public void MixedScriptsNeedADominantLanguage() =>
        Gen.Byte.Sample(static count =>
        {
            var length = MinLetters + count;
            return LanguageGuesser.Guess($"{new string('漢', length)}か") == "ja"
                && LanguageGuesser.Guess($"{new string('δ', length)}{new string('ש', length)}{new string('x', length)}") is null;
        });
}
