// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks object stream headers independently of the cross-reference table.</summary>
public sealed class ObjectStreamIndexFuzzTests
{
    /// <summary>The number of entries in a generated two-object stream.</summary>
    private const int Pair = 2;

    /// <summary>A stale slot hint still finds the object by number and never returns a different object instead.</summary>
    [Test]
    public void NumberTakesPriorityOverTheHint() =>
        Gen.Select(Gen.Int, Gen.Int).Sample(static (first, second) =>
        {
            var text = first.ToString(CultureInfo.InvariantCulture);
            var header = string.Create(CultureInfo.InvariantCulture, $"1 0 2 {text.Length + 1} ");
            var index = Read(header, string.Create(CultureInfo.InvariantCulture, $"{text} {second}"));
            using var document = StructureDocuments.Open(string.Empty);
            var store = document.Objects;
            return index.Count == Pair && index.Numbers.SequenceEqual([1, Pair]) && index.ParseAt(0, store).AsInteger() == first
                && index.Parse(Pair, 0, store).AsInteger() == second && index.Parse(Pair, -1, store).AsInteger() == second
                && index.Parse(0, 0, store).IsNull;
        });

    /// <summary>Short headers retain only complete number-offset pairs. Invalid offsets do not resolve.</summary>
    [Test]
    public void IncompleteEntriesNeverBecomeObjects() =>
        Gen.Select(Gen.OneOf("bad 0", ". 0", "1 bad", "1 .", string.Empty), Gen.Bool).Sample(static (broken, before) =>
        {
            var index = Read($"1 0 {broken}", " null");
            var badOffset = before ? int.MinValue : int.MaxValue;
            var invalid = Read(string.Create(CultureInfo.InvariantCulture, $"1 {badOffset} "), "null");
            using var document = StructureDocuments.Open(string.Empty);
            return index.Count == 1 && index.TryParse(1, 0, document.Objects, out var value) && value.IsNull
                && !invalid.TryParse(1, 0, document.Objects, out _);
        });

    /// <summary>Builds the index over an uncompressed object stream.</summary>
    /// <param name="header">The object numbers and relative offsets.</param>
    /// <param name="body">The packed PDF values.</param>
    /// <returns>The decoded index.</returns>
    private static ObjectStreamIndex Read(string header, string body)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.N, PdfValue.FromInteger(Pair));
        dictionary.Set(KnownName.First, PdfValue.FromInteger(header.Length));
        return ObjectStreamIndex.Read(new(dictionary, Encoding.ASCII.GetBytes($"{header}{body}")));
    }
}
