// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the six-number matrix operand, its identity fallback and trailing operands.</summary>
public sealed class ContentOperandsFuzzTests
{
    /// <summary>Only a complete numeric prefix of six operands constructs a transform.</summary>
    [Test]
    public void ReadMatrixUsesOnlySixLeadingNumbers() =>
        Gen.Select(Gen.Byte, Gen.Int[0, ContentOperands.MatrixNumbers + 1], Gen.Bool, Gen.Bool).Sample(static (x, count, present, invalid) =>
        {
            var dictionary = new PdfDictionary(null);
            var array = new PdfArray(null);
            for (var i = 0; i < count; i++)
            {
                array.Add(i == 0 && invalid ? PdfValue.FromBoolean(true) : PdfValue.FromInteger(x + i));
            }

            if (present)
            {
                dictionary.Set(KnownName.Matrix, PdfValue.FromArray(array));
            }

            var expected = present && !invalid && count >= ContentOperands.MatrixNumbers
                ? new Matrix3x2(x, x + 1, x + ContentGraphicsState.MatrixC, x + ContentGraphicsState.MatrixD, x + ContentGraphicsState.MatrixE, x + ContentGraphicsState.MatrixF)
                : Matrix3x2.Identity;
            return ContentOperands.ReadMatrix(dictionary, KnownName.Matrix) == expected;
        });
}
