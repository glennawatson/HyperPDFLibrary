// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares random values by content, against the rules the comparison states.</summary>
public sealed class PdfValueEqualityFuzzTests
{
    /// <summary>The number of generated pairs.</summary>
    private const int Samples = 100_000;

    /// <summary>The deepest value generated.</summary>
    private const int Depth = 3;

    /// <summary>The most items in a generated array.</summary>
    private const int Items = 3;

    /// <summary>A depth past the deepest the comparison follows.</summary>
    private const int TooDeep = 80;

    /// <summary>The kinds of value generated.</summary>
    private const int Kinds = 7;

    /// <summary>The kind built as a string.</summary>
    private const int Text = 2;

    /// <summary>The kind built as an array.</summary>
    private const int List = 3;

    /// <summary>The kind built as a dictionary.</summary>
    private const int Map = 4;

    /// <summary>The kind built as a stream.</summary>
    private const int Data = 5;

    /// <summary>The values of a dictionary, or no dictionary.</summary>
    private static readonly Gen<Keys> Dictionaries = Gen.Select(
        Gen.Bool,
        Gen.Int[0, Items],
        Gen.Int[0, Items],
        static (present, v, t) => present ? new Keys(true, v, t) : new Keys(false, 0, 0));

    /// <summary>Arrays of the same element are equal only when they are as long as each other.</summary>
    [Test]
    public void ArraysOfDifferentLengthsDiffer() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Range(0, Items)), Gen.Const(shape.Range(0, Items)), Gen.Int)).Sample(
            static (first, second, element) =>
            {
                var left = PdfValue.FromArray(new(null, [.. Enumerable.Repeat(PdfValue.FromInteger(element), first)]));
                var right = PdfValue.FromArray(new(null, [.. Enumerable.Repeat(PdfValue.FromInteger(element), second)]));
                return PdfValueEquality.Equal(left, right) == (first == second);
            });

    /// <summary>A value built twice from one description equals itself.</summary>
    [Test]
    public void ValuesBuiltAlikeAreEqual() =>
        Value(Depth).Sample(static node => PdfValueEquality.Equal(Build(node), Build(node)), iter: Samples);

    /// <summary>Equality does not depend on the order of the arguments.</summary>
    [Test]
    public void EqualityIsSymmetric() =>
        Gen.Select(Value(Depth), Value(Depth)).Sample(
            static (left, right) => PdfValueEquality.Equal(Build(left), Build(right)) == PdfValueEquality.Equal(Build(right), Build(left)),
            iter: Samples);

    /// <summary>A key is compared in either dictionary, a missing dictionary reads as empty, and ignored keys are left out.</summary>
    [Test]
    public void KeysAndIgnoredKeysAreCompared() =>
        Gen.Select(Dictionaries, Dictionaries, Gen.Bool).Sample(
            static (left, right, ignore) =>
            {
                var one = Dictionary(left);
                var two = Dictionary(right);
                ReadOnlySpan<KnownName> ignored = ignore ? [KnownName.V] : [];
                var differs = (!ignore && left.V != right.V) || left.T != right.T;
                return PdfValueEquality.KeyEqual(one, two, KnownName.V) == (left.V == right.V)
                    && ((one is null || two is null) || PdfValueEquality.DiffersOutside(one, two, ignored) == differs);
            },
            iter: Samples);

    /// <summary>References compare by object number, whatever their generation.</summary>
    [Test]
    public void ReferencesCompareByNumber() =>
        Gen.Select(Gen.Int[1, Items], Gen.Int[1, Items], Gen.Int[0, ushort.MaxValue], Gen.Int[0, ushort.MaxValue]).Sample(
            static (first, second, older, newer) =>
                PdfValueEquality.Equal(PdfValue.FromReference(new(first, older)), PdfValue.FromReference(new(second, newer))) == (first == second),
            iter: Samples);

    /// <summary>Arrays built alike are equal as far as the nesting limit, and not beyond it; a stream equals itself.</summary>
    [Test]
    public void DeepValuesAreEqualOnlyWithinTheLimit() =>
        Gen.Select(Gen.Int[0, TooDeep], Gen.Byte).Sample(
            static (depth, data) =>
            {
                var stream = PdfValue.FromStream(new(new(null), [data]));
                return PdfValueEquality.Equal(Nest(depth), Nest(depth)) == depth <= PdfLimits.MaxNesting + 1
                    && PdfValueEquality.Equal(stream, stream);
            });

    /// <summary>Makes a dictionary holding the generated values, or none.</summary>
    /// <param name="entries">The values.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary? Dictionary(Keys entries)
    {
        if (!entries.Present)
        {
            return null;
        }

        var dictionary = new PdfDictionary(null);
        if (entries.V > 0)
        {
            dictionary.Set(KnownName.V, PdfValue.FromInteger(entries.V));
        }

        if (entries.T > 0)
        {
            dictionary.Set(KnownName.T, PdfValue.FromInteger(entries.T));
        }

        return dictionary;
    }

    /// <summary>Makes arrays inside arrays.</summary>
    /// <param name="depth">How many.</param>
    /// <returns>The outermost array.</returns>
    private static PdfValue Nest(int depth)
    {
        var value = PdfValue.FromInteger(depth);
        for (var i = 0; i < depth; i++)
        {
            value = PdfValue.FromArray(new(null, [value]));
        }

        return value;
    }

    /// <summary>Generates a description of a value.</summary>
    /// <param name="depth">The deepest nesting still allowed.</param>
    /// <returns>The generator.</returns>
    private static Gen<Node> Value(int depth)
    {
        var leaf = Gen.Select(Gen.Int[0, Kinds - 1], Gen.Int[0, 1], Gen.Bool);
        return depth == 0
            ? leaf.Select(static (kind, number, flag) => new Node(kind, number, flag, []))
            : Gen.Select(leaf, Value(depth - 1).Array[0, Items]).Select(static (head, kids) => new Node(head.Item1, head.Item2, head.Item3, kids));
    }

    /// <summary>Builds a new value from a description.</summary>
    /// <param name="node">The description.</param>
    /// <returns>The value.</returns>
    private static PdfValue Build(Node node)
    {
        var items = Array.ConvertAll(node.Kids, Build);
        return node.Kind switch
        {
            0 => PdfValue.FromInteger(node.Number),
            1 => PdfValue.FromReference(new(node.Number + 1, node.Flag ? 1 : 0)),
            Text => PdfValue.FromString([(byte)node.Number]),
            List => PdfValue.FromArray(new(null, items)),
            Map => PdfValue.FromDictionary(Entries(items)),
            Data => PdfValue.FromStream(new(Entries(items), [(byte)node.Number, 0, 0], 0, node.Flag ? 1 : 1 + 1, default, node.Number == 0)),
            _ => default,
        };
    }

    /// <summary>Makes a dictionary of up to the generated values.</summary>
    /// <param name="items">The values.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Entries(PdfValue[] items)
    {
        var dictionary = new PdfDictionary(null);
        ReadOnlySpan<KnownName> keys = [KnownName.V, KnownName.DV, KnownName.T];
        for (var i = 0; i < items.Length; i++)
        {
            dictionary.Set(keys[i], items[i]);
        }

        return dictionary;
    }

    /// <summary>One described value.</summary>
    /// <param name="Kind">Its kind.</param>
    /// <param name="Number">A small number it holds.</param>
    /// <param name="Flag">A switch.</param>
    /// <param name="Kids">The values inside it.</param>
    private sealed record Node(int Kind, int Number, bool Flag, Node[] Kids);

    /// <summary>The values of a generated dictionary; zero leaves a key out.</summary>
    /// <param name="Present">Whether there is a dictionary.</param>
    /// <param name="V">The /V value.</param>
    /// <param name="T">The /T value.</param>
    private sealed record Keys(bool Present, int V, int T);
}
