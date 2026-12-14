// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF value comparisons across independent revisions, including their separate name tables.</summary>
public sealed class PdfValueComparerFuzzTests
{
    /// <summary>Rounding an integer to double cannot hide a changed integer or make a distinct real equal to it.</summary>
    [Test]
    public void IntegerComparisonsRetainAllBits() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, negative) =>
        {
            const long FirstInexact = (1L << 53) + 1;
            const double NearZero = 1e-10;
            var names = new PdfNameTable();
            var number = FirstInexact + ((long)suffix << 1);
            var value = PdfValue.FromInteger(negative ? -number : number);
            var rounded = PdfValue.FromReal(value.AsNumber());
            var next = PdfValue.FromInteger(value.AsInteger() + 1);
            return Equal(value, value) && !Equal(value, next) && !Equal(value, rounded) && !Equal(rounded, value)
                && Equal(rounded, rounded) && Equal(PdfValue.FromReal(NearZero), PdfValue.FromInteger(0))
                && Equal(PdfValue.FromInteger(1), PdfValue.FromReal(1)) && !Equal(value, PdfValue.Null);

            bool Equal(PdfValue a, PdfValue b) => PdfValueComparer.Equal(a, names, b, names);
        });

    /// <summary>Names compare by spelling, and arrays compare raw items and their count without following references.</summary>
    [Test]
    public void DictionariesAndArraysUseRevisionLocalNames() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (bytes, suffix) =>
        {
            var left = new PdfNameTable();
            var right = new PdfNameTable();
            _ = right.Intern("padding");
            var key = $"Key{suffix}";
            var a = new PdfDictionary(null);
            var b = new PdfDictionary(null);
            var first = new PdfArray(null, [PdfValue.FromName(left.Intern(key)), PdfValue.FromReference(new(1, 0)), PdfValue.FromString(bytes)]);
            var second = new PdfArray(null, [PdfValue.FromName(right.Intern(key)), PdfValue.FromReference(new(1, 0)), PdfValue.FromString(bytes.ToArray())]);
            a.Set(left.Intern(key), PdfValue.FromArray(first));
            b.Set(right.Intern(key), PdfValue.FromArray(second));
            if (!PdfValueComparer.Equal(PdfValue.FromDictionary(a), left, PdfValue.FromDictionary(b), right))
            {
                return false;
            }

            first.Add(PdfValue.FromBoolean(true));
            var shorter = !Same();
            second.Add(PdfValue.Null);
            return shorter && !Same() && !PdfValueComparer.DictionaryEqual(new(left, right), a, b, [], PdfLimits.MaxNesting);

            bool Same() => PdfValueComparer.Equal(PdfValue.FromArray(first), left, PdfValue.FromArray(second), right);
        });

    /// <summary>Encoded stream bytes and every dictionary entry except Length affect stream equality.</summary>
    [Test]
    public void StreamLengthIsIgnoredButContentsAreNot() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var names = new PdfNameTable();
            var a = new PdfDictionary(null);
            var b = new PdfDictionary(null);
            var left = PdfValue.FromStream(new(a, bytes));
            var right = PdfValue.FromStream(new(b, bytes.ToArray()));
            a.Set(KnownName.Length, PdfValue.FromInteger(bytes.Length));
            if (!Same(right) || Same(PdfValue.FromStream(new(b, [.. bytes, 1]))))
            {
                return false;
            }

            b.Set(KnownName.Length, PdfValue.FromInteger(1));
            b.Set(KnownName.Type, PdfValue.FromName(KnownName.XObject));
            return !Same(right) && !PdfValueComparer.DictionaryEqual(new(names, names), b, a, [], 0);

            bool Same(PdfValue candidate) => PdfValueComparer.Equal(left, names, candidate, names);
        });

    /// <summary>Streams whose raw bytes differ are equal only when both are encrypted and decode to the same data.</summary>
    [Test]
    public void RewrittenEncryptedStreamsCompareByContent() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (bytes, leftEncrypted, rightEncrypted, sameData) =>
        {
            var names = new PdfNameTable();
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.ASCIIHexDecode));
            byte[] data = [.. bytes, 0];
            var upper = Encoding.ASCII.GetBytes($"{Convert.ToHexString(data)}>");
            var other = sameData ? data : [.. bytes, 1];
            var lower = Encoding.ASCII.GetBytes($"{Convert.ToHexStringLower(other)} >");
            var left = PdfValue.FromStream(new(dictionary, upper, 0, upper.Length, default, leftEncrypted));
            var right = PdfValue.FromStream(new(dictionary, lower, 0, lower.Length, default, rightEncrypted));
            return PdfValueComparer.Equal(left, names, right, names) == (leftEncrypted && rightEncrypted && sameData);
        });
}
