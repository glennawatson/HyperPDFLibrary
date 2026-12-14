// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Removes entries from every shape of name tree and checks what is left against a sorted set.</summary>
public sealed class PdfNameTreeRemovalFuzzTests
{
    /// <summary>The keys a generated tree draws from.</summary>
    private const string Alphabet = "abcdef";

    /// <summary>The names split between the two leaves of a balanced tree.</summary>
    private const int Leaves = 2;

    /// <summary>A tree written directly in <c>/Names</c>.</summary>
    private const int Direct = 0;

    /// <summary>A tree that is one indirect leaf.</summary>
    private const int Leaf = 1;

    /// <summary>A two-level tree with limits.</summary>
    private const int TwoLevel = 2;

    /// <summary>A tree whose kid has no limits.</summary>
    private const int NoLimits = 3;

    /// <summary>A leaf whose names are an indirect array.</summary>
    private const int IndirectNames = 4;

    /// <summary>The number of ways a tree is written in the file.</summary>
    private const int Shapes = 5;

    /// <summary>The number of generated trees.</summary>
    private const int Samples = 64;

    /// <summary>The object number of the tree root.</summary>
    private const int Root = 3;

    /// <summary>Removal reports whether the name was there, keeps every other entry and drops a tree left empty.</summary>
    [Test]
    public void RemovalKeepsEveryOtherEntry() =>
        Gen.Select(Gen.Int[1, (1 << Alphabet.Length) - 1], Gen.Int[0, Alphabet.Length - 1], Gen.Bool).Sample(
            static (mask, removed, otherTree) =>
            {
                var keys = new List<string>();
                for (var i = 0; i < Alphabet.Length; i++)
                {
                    if ((mask & (1 << i)) != 0)
                    {
                        keys.Add(Alphabet.Substring(i, 1));
                    }
                }

                var target = Alphabet.Substring(removed, 1);
                for (var shape = 0; shape < Shapes; shape++)
                {
                    if (!Matches(shape, keys, target, otherTree))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A <c>/Names</c> entry that names something other than a dictionary is replaced when a name is added.</summary>
    [Test]
    public void AddingReplacesAnUnusableNamesEntry() =>
        Gen.OneOf(Gen.Const("7"), Gen.Const("[1]"), Gen.Const("(text)"), Gen.Const("null")).Sample(static names =>
        {
            using var document = PdfDocumentReader.Open(
                MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R /Names 3 0 R >>", "<< /Type /Pages /Count 0 /Kids [] >>", names),
                null);
            PdfDocumentNameTrees.SetEntry(document, PdfNameTreeKind.Destinations, "added", PdfValue.FromInteger(1));
            return PdfDocumentNameTrees.GetEntries(document, PdfNameTreeKind.Destinations).Single().Name == "added";
        });

    /// <summary>Removes a name from one written shape of a tree.</summary>
    /// <param name="shape">How the tree is written.</param>
    /// <param name="keys">The names in the tree, sorted.</param>
    /// <param name="target">The name to remove.</param>
    /// <param name="otherTree">Whether <c>/Names</c> holds a second tree, so it survives the first being emptied.</param>
    /// <returns><see langword="true"/> when the result matches the set of names.</returns>
    private static bool Matches(int shape, List<string> keys, string target, bool otherTree)
    {
        using var document = PdfDocumentReader.Open(Build(shape, keys, otherTree), null);
        var expected = new List<string>(keys);
        var found = expected.Remove(target);
        var removed = PdfDocumentNameTrees.RemoveEntry(document, PdfNameTreeKind.Destinations, target);
        var left = PdfDocumentNameTrees.GetEntries(document, PdfNameTreeKind.Destinations).Select(static entry => entry.Name);
        return removed == found && left.SequenceEqual(expected);
    }

    /// <summary>Builds a file whose <c>/Dests</c> name tree is written one way.</summary>
    /// <param name="shape">How the tree is written.</param>
    /// <param name="keys">The names, sorted.</param>
    /// <param name="otherTree">Whether <c>/Names</c> holds a second tree.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(int shape, List<string> keys, bool otherTree)
    {
        var other = otherTree ? " /IDS << /Names [(z) 9] >>" : string.Empty;
        var whole = $"<< /Names [{Pairs(keys, 0, keys.Count)}] >>";
        var tree = shape == Direct ? whole : $"{Root} 0 R";
        List<string> objects =
        [
            $"<< /Type /Catalog /Pages 2 0 R /Names << /Dests {tree}{other} >> >>",
            "<< /Type /Pages /Count 0 /Kids [] >>",
        ];
        switch (shape)
        {
            case Leaf:
            {
                objects.Add(whole);
                break;
            }

            case TwoLevel:
            {
                AddTwoLevels(objects, keys);
                break;
            }

            case NoLimits:
            {
                // A kid without /Limits cannot be edited in place, so the tree is rebuilt.
                objects.Add("<< /Kids [4 0 R] >>");
                objects.Add(whole);
                break;
            }

            case IndirectNames:
            {
                // An indirect /Names array cannot be edited in place either.
                objects.Add("<< /Names 4 0 R >>");
                objects.Add($"[{Pairs(keys, 0, keys.Count)}]");
                break;
            }

            default:
            {
                break;
            }
        }

        return MiniPdf.Build([.. objects]);
    }

    /// <summary>Adds a balanced two-level tree; a single name leaves the second leaf out.</summary>
    /// <param name="objects">The file's objects.</param>
    /// <param name="keys">The names, sorted.</param>
    private static void AddTwoLevels(List<string> objects, List<string> keys)
    {
        var middle = (keys.Count + 1) / Leaves;
        var split = middle < keys.Count;
        objects.Add(split ? "<< /Kids [4 0 R 5 0 R] >>" : "<< /Kids [4 0 R] >>");
        objects.Add($"<< /Limits [({keys[0]}) ({keys[middle - 1]})] /Names [{Pairs(keys, 0, middle)}] >>");
        if (split)
        {
            objects.Add($"<< /Limits [({keys[middle]}) ({keys[^1]})] /Names [{Pairs(keys, middle, keys.Count)}] >>");
        }
    }

    /// <summary>Writes a run of name and value pairs.</summary>
    /// <param name="keys">The names.</param>
    /// <param name="start">The first name.</param>
    /// <param name="end">The name after the last.</param>
    /// <returns>The array items.</returns>
    private static string Pairs(List<string> keys, int start, int end) =>
        string.Join(' ', keys.Skip(start).Take(end - start).Select(static (key, i) => string.Create(CultureInfo.InvariantCulture, $"({key}) {i}")));
}
