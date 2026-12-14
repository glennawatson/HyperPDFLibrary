// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks stream line endings and declared lengths without involving a PDF writer.</summary>
public sealed class PdfAStreamSyntaxFuzzTests
{
    /// <summary>There may be no bytes after stream, or its data may be empty. Neither case permits reading before byte zero.</summary>
    [Test]
    public void EmptyStreamAndMissingTerminatorDiffer() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(string.Empty, "\n", "\r", "\r\n")), Gen.Const(shape.Flag()))).Sample(static (lineEnd, marker) =>
        {
            var bytes = Encoding.ASCII.GetBytes(lineEnd + (marker ? "endstream" : string.Empty));
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(bytes, 0, buffer);
            return PdfAStreamSyntax.Check(ref reader, null, new()) == marker;
        });

    /// <summary>A closing keyword must be a whole token. The declared length measures data bytes and not the line ends around them.</summary>
    [Test]
    public void DelimitersAndLengthsAreIndependent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("\r", "\n", "\r\n", string.Empty)),
            Gen.Const(shape.Pick("\r", "\n", "\r\n", string.Empty)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(-1L, 0L, 1L, long.MaxValue))))
            .Sample(
                static (leading, trailing, hasEnd, declared, difference) =>
                {
                    const string data = "endstreamX";
                    var bytes = Encoding.ASCII.GetBytes($"{leading}{data}{trailing}{(hasEnd ? "endstream" : string.Empty)}");
                    using var buffer = new PdfASyntaxBuffer();
                    var reader = new PdfASyntaxReader(bytes, 0, buffer);
                    var findings = new PdfAObjectFindings();
                    var size = difference == long.MaxValue ? difference : data.Length + difference;
                    long? length = declared ? size : null;
                    var read = PdfAStreamSyntax.Check(ref reader, length, findings);
                    if (!hasEnd)
                    {
                        return !read && findings.Count == 0;
                    }

                    var spacing = leading.EndsWith('\n') && trailing.Length > 0;
                    var sized = length == data.Length || (trailing == "\r\n" && length == data.Length + 1);
                    return read && reader.Position == bytes.Length && findings.Count == (spacing ? 0 : 1) + (sized ? 0 : 1);
                },
                iter: FuzzInputs.CombinedCases);
}
