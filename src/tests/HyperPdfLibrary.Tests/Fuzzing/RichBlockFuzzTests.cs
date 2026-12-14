// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership of pooled text blocks and line breaks across encoded runs.</summary>
public sealed class RichBlockFuzzTests
{
    /// <summary>A block above this length is not retained in the pool.</summary>
    private const int Large = 16_385;

    /// <summary>The lines in the mixed-newline run.</summary>
    private const int Lines = 3;

    /// <summary>The final line includes its trailing space.</summary>
    private const int LastLineLength = 2;

    /// <summary>Two borrowers cannot own the same block and a returned block does not retain the previous lines.</summary>
    [Test]
    public void ReturnedBlocksResetTheirRunsAndLines() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, large) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var font = FormFont.CreateFallback(doc.Objects);
            RichBlock?[] pool = [null];
            var block = RichBlock.Rent(1, pool);
            using var other = RichBlock.Rent(1, pool);
            try
            {
                block.SetRun(0, font, 1, RichStyle.None, new string('A', large ? Large + extra : extra), budget.Token);
                block.Flow();
                block.SetRun(0, font, 1, RichStyle.None, "A\nB\r\nC ", budget.Token);
                block.Flow();
                block.Wrap(float.MaxValue, budget.Token);
                if (block.LineCount != Lines || block.GetLine(0).Length != 1 || block.GetLine(1).Length != 1 || block.GetLine(block.LineCount - 1).Length != LastLineLength)
                {
                    return false;
                }
            }
            finally
            {
                block.Dispose();
            }

            block.Dispose();
            using var reused = RichBlock.Rent(0, pool);
            return ReferenceEquals(reused, block) != large && reused.Length == 0 && reused.LineCount == 0 && reused.RunCount == 0 && !ReferenceEquals(reused, other);
        });
}
