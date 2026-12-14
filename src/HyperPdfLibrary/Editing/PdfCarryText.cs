// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Editing;

/// <summary>Makes names unique when carried structures meet the target's, keeping the encoding of the name they rename.</summary>
internal static class PdfCarryText
{
    /// <summary>Gets the text a name stands for, used to compare names whatever their encoding.</summary>
    /// <param name="bytes">The string's bytes.</param>
    /// <returns>The text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Key(ReadOnlySpan<byte> bytes) => PdfText.Decode(bytes);

    /// <summary>Picks a name that is not used yet, adding it to the used names.</summary>
    /// <param name="name">The wanted name's bytes.</param>
    /// <param name="used">The names in use, by <see cref="Key"/>.</param>
    /// <returns>The wanted name when free, otherwise it with <c>_1</c>, <c>_2</c> and so on added.</returns>
    internal static byte[] Unique(byte[] name, HashSet<string> used)
    {
        if (used.Add(Key(name)))
        {
            return name;
        }

        var number = 1;
        var candidate = WithTextSuffix(name, number);
        while (!used.Add(Key(candidate)))
        {
            number++;
            candidate = WithTextSuffix(name, number);
        }

        return candidate;
    }

    /// <summary>Adds an ASCII suffix to a resource name without changing its original bytes.</summary>
    /// <param name="name">The name's bytes.</param>
    /// <param name="number">The number.</param>
    /// <returns>The new bytes.</returns>
    internal static byte[] WithSuffix(ReadOnlySpan<byte> name, int number)
    {
        var suffix = string.Create(CultureInfo.InvariantCulture, $"_{number}");
        var result = new byte[name.Length + suffix.Length];
        name.CopyTo(result);
        _ = Encoding.ASCII.GetBytes(suffix, result.AsSpan(name.Length));
        return result;
    }

    /// <summary>Appends a suffix to text without treating a UTF-16 code unit as a single byte.</summary>
    /// <param name="name">The original text string.</param>
    /// <param name="number">The suffix number.</param>
    /// <returns>The renamed string. Nonstandard little-endian input is written in standard PDF encoding.</returns>
    private static byte[] WithTextSuffix(ReadOnlySpan<byte> name, int number) =>
        name is [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..]
            ? PdfText.Encode(string.Create(CultureInfo.InvariantCulture, $"{Key(name)}_{number}"), name, null)
            : WithSuffix(name, number);
}
