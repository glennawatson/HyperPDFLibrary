// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pooled text growth and reuse against ordinary string concatenation.</summary>
public sealed class TextExportSinkFuzzTests
{
    /// <summary>A default or preallocated sink retains all characters on growth and no characters after release.</summary>
    [Test]
    public void RentalLifetimeSeparatesSuccessiveWrites() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Char).Sample(static (bytes, allocated, letter) =>
        {
            var text = Encoding.Latin1.GetString(bytes);
            var sink = allocated ? new TextExportSink(1) : default;
            var first = WriteAndRelease(ref sink, text, letter);
            var second = WriteAndRelease(ref sink, string.Empty, letter);
            var empty = sink.Build();
            sink.Dispose();
            return first == $"{letter}{text}{letter}" && second == new string(letter, 1 + 1) && empty.Length == 0;
        });

    /// <summary>Writes one lifetime of the shared scratch slot and returns its data before releasing it.</summary>
    /// <param name="sink">The scratch slot.</param>
    /// <param name="text">The text between the markers.</param>
    /// <param name="letter">The leading and trailing marker.</param>
    /// <returns>The text built from the three writes.</returns>
    private static string WriteAndRelease(ref TextExportSink sink, string text, char letter)
    {
        try
        {
            sink.Append(letter);
            sink.Append(text);
            sink.Append(letter);
            return sink.Build();
        }
        finally
        {
            sink.Dispose();
        }
    }
}
