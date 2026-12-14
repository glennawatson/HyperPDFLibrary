// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks typed values, their object identity and typed dictionary lookups.</summary>
public sealed class PdfValueFuzzTests
{
    /// <summary>Each value retains its kind and agrees with its boxed copy, but never equals an unrelated object.</summary>
    [Test]
    public void ValuesRetainKindAndIdentity() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Int).Sample(static (bytes, id) =>
        {
            var dictionary = new PdfDictionary(null);
            var stream = new PdfStream(dictionary, bytes);
            var reference = new PdfObjectId(id, ~id);
            PdfValue[] values =
            [
                PdfValue.Null, PdfValue.FromBoolean(true), PdfValue.FromInteger(id), PdfValue.FromReal(id), PdfValue.FromName(PdfName.FromKnownName(KnownName.Page)),
                PdfValue.FromString(bytes), PdfValue.FromArray(new(null)), PdfValue.FromDictionary(dictionary), PdfValue.FromStream(stream), PdfValue.FromReference(reference),
            ];
            foreach (var value in values)
            {
                object boxed = value;
                if (!value.Equals(boxed) || value.Equals(dictionary) || value.GetHashCode() != boxed.GetHashCode()
                    || values.Count(other => value == other) != 1 || values.Count(other => value != other) != values.Length - 1)
                {
                    return false;
                }
            }

            return values.Select(static value => value.Kind).Distinct().Count() == values.Length && PdfValue.FromReference(reference).AsReference() == reference
                && PdfValue.FromStream(stream).AsDictionary() == dictionary && PdfValue.FromStream(stream).AsStream() == stream;
        });

    /// <summary>Numeric accessors truncate real values but return caller defaults for names and missing entries.</summary>
    [Test]
    public void NumericDictionaryAccessKeepsFallbacks() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(static (integer, real) =>
        {
            var dictionary = new PdfDictionary(null);
            var value = real ? PdfValue.FromReal(integer) : PdfValue.FromInteger(integer);
            dictionary.Set(KnownName.N, value);
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            var name = dictionary.Get(KnownName.Type);
            return Math.Abs(dictionary.GetNumber(KnownName.N) - integer) < double.Epsilon && Math.Abs(dictionary.GetNumber(KnownName.N, -1) - integer) < double.Epsilon
                && Math.Abs(dictionary.GetSingle(KnownName.N, -1) - (float)integer) < float.Epsilon && dictionary.GetInteger(KnownName.N, -1) == integer
                && dictionary.GetInt32(KnownName.N, -1) == integer && dictionary.GetInteger(KnownName.Type, -1) == -1
                && Math.Abs(dictionary.GetNumber(KnownName.Type, -1) + 1) < double.Epsilon && Math.Abs(dictionary.GetSingle(KnownName.Type, -1) + 1) < float.Epsilon
                && dictionary.GetNumber(KnownName.A) == 0 && name.TryGetName(out var found) && found == KnownName.Page
                && !value.TryGetName(out _) && !name.AsBoolean() && name.AsBoolean(true);
        });
}
