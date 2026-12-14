// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF array edits against the same edits on an ordinary list of numbers.</summary>
public sealed class PdfArrayFuzzTests
{
    /// <summary>Inserting and removing items in a clone leaves the original items in order.</summary>
    [Test]
    public void EditingClonePreservesOriginal() =>
        Gen.Select(FuzzInputs.Bytes, Gen.UInt, Gen.Byte).Sample(static (bytes, position, value) =>
        {
            var values = Array.ConvertAll(bytes, static n => PdfValue.FromInteger(n));
            var original = new PdfArray(null, values);
            var index = (int)(position % ((uint)values.Length + 1));
            var expected = values.ToList();
            var added = PdfValue.FromInteger(value);
            expected.Insert(index, added);
            var inserted = expected.ToArray();
            foreach (var copy in new[] { original.Clone(), original.CloneWithRoom(1) })
            {
                copy.Insert(index, added);
                if (copy.Owner != original.Owner || !copy.Items.SequenceEqual(inserted) || copy.GetInt32(index) != value)
                {
                    return false;
                }

                copy.SetAt(index, PdfValue.FromBoolean(true));
                if (!copy.Get(index).AsBoolean())
                {
                    return false;
                }

                copy.RemoveAt(index);
                if (!copy.Items.SequenceEqual(values) || !copy.GetRaw(-1).IsNull || !copy.GetRaw(copy.Count).IsNull)
                {
                    return false;
                }
            }

            return original.Items.SequenceEqual(values);
        });
}
