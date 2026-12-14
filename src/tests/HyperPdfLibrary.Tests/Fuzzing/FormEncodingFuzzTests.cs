// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field fallback encoding for printable ASCII, controls and characters in and outside WinAnsi.</summary>
public sealed class FormEncodingFuzzTests
{
    /// <summary>The replacement is used only when a character has no WinAnsi glyph or recognised whitespace mapping.</summary>
    [Test]
    public void FallbackUsesWinAnsiAndItsWhitespaceRules() =>
        Gen.Int[' ', '~'].Sample(static code =>
            FormEncoding.EncodeCharacter((char)code) == code
            && FormEncoding.EncodeCharacter('\t') == ' '
            && FormEncoding.EncodeCharacter('\n') == '\n'
            && FormEncoding.EncodeCharacter('€') == 0x80
            && FormEncoding.EncodeCharacter('Ω') == '?'
            && FormEncoding.EncodeCharacter('\uFFFF') == '?');
}
