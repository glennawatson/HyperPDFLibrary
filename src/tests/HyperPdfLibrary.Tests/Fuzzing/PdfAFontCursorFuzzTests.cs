// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks positions in big-endian embedded font data.</summary>
public sealed class PdfAFontCursorFuzzTests
{
    /// <summary>Both endpoints are valid seek positions. An out-of-range seek leaves the previous position unchanged.</summary>
    [Test]
    public void SeekValidatesBeforeMoving() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, beginning, negative) =>
        {
            var cursor = new PdfAFontCursor(bytes);
            var position = beginning ? 0 : bytes.Length;
            cursor.Seek(position);
            try
            {
                cursor.Seek(negative ? -1 : bytes.Length + 1L);
                return false;
            }
            catch (InvalidDataException)
            {
                return cursor.Position == position && cursor.Length == bytes.Length;
            }
        });
}
