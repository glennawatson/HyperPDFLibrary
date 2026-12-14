// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character, array and span reads against a StringReader after the same sequence of reads.</summary>
public sealed class MemoryTextReaderFuzzTests
{
    /// <summary>Reading a slice leaves the unused buffer alone and advances exactly the number of characters returned.</summary>
    [Test]
    public void ReadsAgreeWithStringReader() =>
        Gen.Select(Gen.String, FuzzInputs.Bytes).Sample(static (text, choices) =>
        {
            using var actual = new MemoryTextReader(text.AsMemory());
            using var expected = new StringReader(text);
            var found = new char[byte.MaxValue + 1];
            var wanted = new char[found.Length];
            foreach (var count in choices)
            {
                if (actual.Peek() != expected.Peek() || actual.Read() != expected.Read())
                {
                    return false;
                }

                var copied = int.IsEvenInteger(count) ? actual.Read(found, 1, count) : actual.Read(found.AsSpan(1, count));
                if (copied != expected.Read(wanted.AsSpan(1, count)) || !found.AsSpan().SequenceEqual(wanted))
                {
                    return false;
                }
            }

            return actual.ReadToEnd() == expected.ReadToEnd() && actual.Read() == -1 && actual.Peek() == -1;
        });
}
