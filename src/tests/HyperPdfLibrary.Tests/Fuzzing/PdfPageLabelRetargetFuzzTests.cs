// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Moves page label styles into a new document and checks that sharing and plain labels survive.</summary>
public sealed class PdfPageLabelRetargetFuzzTests
{
    /// <summary>The number of distinct styles in the source.</summary>
    private const int Styles = 3;

    /// <summary>The most labels generated.</summary>
    private const int Labels = 12;

    /// <summary>Each label keeps its number; labels that shared a style share one copy, and a label without a style stays without one.</summary>
    [Test]
    public void SharedStylesStayShared() =>
        Gen.Select(Gen.Int[-1, Styles - 1], Gen.Int[1, 100]).Array[1, Labels].Sample(static picked =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var styles = new PdfDictionary[Styles];
            for (var i = 0; i < styles.Length; i++)
            {
                styles[i] = new(store);
                styles[i].Set(KnownName.St, PdfValue.FromInteger(i + 1));
            }

            var source = picked.Select(x => new PdfPageLabel(x.Item1 < 0 ? null : styles[x.Item1], x.Item2)).ToArray();
            var sink = new PdfObjectImporter(new(), store);
            var result = PdfPageLabelWriter.Retarget(source, sink);
            for (var i = 0; i < result.Length; i++)
            {
                if (result[i].Number != source[i].Number || (source[i].Style is null) != (result[i].Style is null))
                {
                    return false;
                }

                for (var j = 0; j < i; j++)
                {
                    if (source[i].Style is not null && ReferenceEquals(source[i].Style, source[j].Style) != ReferenceEquals(result[i].Style, result[j].Style))
                    {
                        return false;
                    }
                }

                if (result[i].Style is { } copy && copy.GetInt32(KnownName.St) != source[i].Style!.GetInt32(KnownName.St))
                {
                    return false;
                }
            }

            return true;
        });
}
