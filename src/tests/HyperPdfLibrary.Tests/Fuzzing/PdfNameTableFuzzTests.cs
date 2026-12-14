// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks stable identifiers and spelling publication as the document's name table grows.</summary>
public sealed class PdfNameTableFuzzTests
{
    /// <summary>Enough unknown spellings to resize the sorted offsets, slot table and byte storage.</summary>
    private const int Names = 72;

    /// <summary>Each spelling keeps its first assigned identifier under repeated lookup across reallocations.</summary>
    [Test]
    public void PublishedSpellingsSurviveGrowth() =>
        Gen.Byte.Sample(static prefix =>
        {
            var table = new PdfNameTable();
            var first = table.Count;
            var spellings = new string[Names];
            var handles = new PdfName[Names];
            for (var i = 0; i < Names; i++)
            {
                var spelling = $"Unknown_{prefix:X2}_{i:X2}";
                spellings[i] = spelling;
                handles[i] = table.Intern(spelling);
            }

            for (var i = 0; i < Names; i++)
            {
                var bytes = Encoding.UTF8.GetBytes(spellings[i]);
                var handle = handles[i];
                var hash = unchecked((uint)ByteArrayComparer.Instance.GetHashCode(bytes.AsSpan()));
                if (table.AddUnknown(bytes, hash) != handle || table.Intern(bytes) != handle || table.GetString(handle) != spellings[i] || !table.NameEquals(handle, bytes)
                    || handle.Id != first + i || PdfNameTable.TryGetKnown(bytes, out _))
                {
                    return false;
                }
            }

            var known = PdfName.FromKnownName(KnownName.Page);
            return table.Count == first + Names && table.GetSpelling(new(int.MaxValue)).IsEmpty && table.GetSpelling(new(-1)).IsEmpty
                && PdfNameTable.GetKnownSpelling(KnownName.Page).SequenceEqual("Page"u8)
                && PdfNameTable.TryGetKnown("Page"u8, out var handleForPage) && handleForPage == known && table.Intern("Page") == known;
        });
}
