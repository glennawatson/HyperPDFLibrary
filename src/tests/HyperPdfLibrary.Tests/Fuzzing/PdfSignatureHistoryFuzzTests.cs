// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks historical signature identity independently of mutable form field names.</summary>
public sealed class PdfSignatureHistoryFuzzTests
{
    /// <summary>Identical signatures and cleared fields cannot replace the historical entry; distinct signed bytes or ranges append a new entry.</summary>
    [Test]
    public void AppendsOnlyDistinctSnapshots() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (code, signed, sameBytes, sameRange, sameName) =>
        {
            var field = new PdfSignatureField(0, [code], [code], string.Empty, string.Empty, null);
            var original = new PdfSignatureDetails(field, "old", default, false, default, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
            var empty = original with { FieldName = "empty", Field = field with { Contents = [], Index = 1 } };
            var bytes = sameBytes ? code : (byte)(code ^ 1);
            var current = original with
            {
                FieldName = sameName ? original.FieldName : "new",
                Field = original.Field with { Contents = signed ? [bytes] : [], ByteRange = [sameRange ? code : code + 1] },
            };
            var history = new List<PdfSignatureDetails> { original, empty };
            PdfSignatureHistory.AddCurrent(history, [current]);
            var retain = signed ? sameRange && sameBytes : sameName;
            return history[0] == original && history[1] == empty
                && (retain ? history.Count == 1 + 1 : history[^1].Field.Index == history.Count - 1 && history[^1].FieldName == current.FieldName && history[^1].IsSigned == signed);
        });
}
