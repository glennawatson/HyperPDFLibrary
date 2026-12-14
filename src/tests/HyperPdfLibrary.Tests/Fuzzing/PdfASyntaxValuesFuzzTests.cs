// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the reader's nesting limit for PDF dictionaries and arrays.</summary>
public sealed class PdfASyntaxValuesFuzzTests
{
    /// <summary>Both container kinds reject a further level at the same boundary; a broken child rejects its enclosing array.</summary>
    [Test]
    public void ContainerDepthIsCheckedBeforeReadingChildren() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (array, atLimit, nested) =>
        {
            var syntax = array ? "[]" : "<< >>";
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(nested ? $"[{syntax}]" : syntax), 0, buffer);
            var start = atLimit ? FuzzInputs.MaximumTokens : FuzzInputs.MaximumTokens - 1;
            var result = PdfASyntaxValues.Read(ref reader, new(), start);
            var expected = array ? PdfASyntaxValue.Array : PdfASyntaxValue.Dictionary;
            return result == (atLimit || nested ? PdfASyntaxValue.Broken : expected);
        });
}
