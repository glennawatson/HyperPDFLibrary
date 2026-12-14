// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that both operator tables ignore values outside the reader's vocabulary.</summary>
public sealed class PdfAOperatorTableFuzzTests
{
    /// <summary>An unassigned number is not a colour operator. Only the reader's explicit unknown token is a recognised undefined operator.</summary>
    [Test]
    public void OutOfRangeValuesHaveNoTraits() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, positive) =>
        {
            var op = (ContentOperator)(positive ? FuzzInputs.MaximumTokens + value : -1 - value);
            return PdfAOperators.Group(op) == PdfAOperatorGroup.None && PdfAOperatorTable.Get(op) == default && PdfAOperatorTable.Get(ContentOperator.Unknown).Role == PdfAOperatorRole.Undefined;
        });
}
