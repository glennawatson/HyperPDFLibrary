// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the traversal stack of a PDF object graph against a sequence of generated values.</summary>
public sealed class PooledValueStackFuzzTests
{
    /// <summary>The stack enumerates in insertion order but pops in the opposite order.</summary>
    [Test]
    public void ValuesPopInReverseOrder() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var values = Array.ConvertAll(bytes, static number => PdfValue.FromInteger(number));
            var stack = default(PooledValueStack);
            try
            {
                if (!stack.Span.IsEmpty)
                {
                    return false;
                }

                foreach (var value in values)
                {
                    stack.Push(value);
                }

                if (!stack.Span.SequenceEqual(values))
                {
                    return false;
                }

                for (var index = values.Length - 1; index >= 0; index--)
                {
                    if (!stack.TryPop(out var value) || value != values[index])
                    {
                        return false;
                    }
                }

                return stack.Count == 0 && !stack.TryPop(out var last) && last == PdfValue.Null;
            }
            finally
            {
                stack.Dispose();
            }
        });
}
