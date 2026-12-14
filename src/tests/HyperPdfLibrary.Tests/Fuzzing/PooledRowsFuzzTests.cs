// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the row offsets and writable zero ranges used by PDF hint tables.</summary>
public sealed class PooledRowsFuzzTests
{
    /// <summary>Empty rows and rows crossing capacity boundaries retain their original entries.</summary>
    [Test]
    public void RowsKeepTheirBoundaries() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (entries, split) =>
        {
            var boundary = Math.Min(entries.Length, split);
            var rows = default(PooledRows);
            var values = default(PooledInts);
            try
            {
                var expected = Array.ConvertAll(entries, static item => (int)item);
                var reserved = values.AddZeros(entries.Length);
                if (reserved.ContainsAnyExcept(0))
                {
                    return false;
                }

                expected.CopyTo(reserved);
                foreach (var value in values.Span[..boundary])
                {
                    rows.Add(value);
                }

                rows.EndRow();
                foreach (var value in values.Span[boundary..])
                {
                    rows.Add(value);
                }

                rows.EndRow();
                const int RowCount = 2;
                return rows.RowCount == RowCount && rows[0].SequenceEqual(expected.AsSpan(0, boundary)) && rows[1].SequenceEqual(expected.AsSpan(boundary));
            }
            finally
            {
                values.Dispose();
                rows.Dispose();
            }
        });
}
