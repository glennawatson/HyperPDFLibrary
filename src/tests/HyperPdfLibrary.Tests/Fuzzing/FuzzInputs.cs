// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// The CsCheck generators the fuzz tests share. CsCheck reads <c>CsCheck_Iter</c>, <c>CsCheck_Time</c> and <c>CsCheck_Seed</c>
/// from the environment, so a longer run or a replay of a reported failure needs no code change.
/// </summary>
internal static class FuzzInputs
{
    /// <summary>The longest random byte input.</summary>
    internal const int MaximumBytes = 4096;

    /// <summary>The most tokens in a generated piece of PDF syntax.</summary>
    internal const int MaximumTokens = 256;

    /// <summary>The sample size for rules whose outcome depends on several independent choices.</summary>
    private const int ConfigurationSamples = 1024;

    /// <summary>The weight of token soup against random bytes: soup reaches deeper, so it runs more often.</summary>
    private const int SoupWeight = 2;

    /// <summary>The largest number mixed into token soup.</summary>
    private const int SoupNumberRange = 100_000;

    /// <summary>The most edits applied to one damaged copy.</summary>
    private const int MaximumEdits = 8;

    /// <summary>The longest run one edit removes or repeats.</summary>
    private const int MaximumEditLength = 64;

    /// <summary>The seconds one input may take before the fuzz test calls it a hang.</summary>
    private const int InputBudgetSeconds = 20;

    /// <summary>The pieces of PDF syntax that token soup is made from, including unbalanced delimiters and keywords.</summary>
    private static readonly string[] SyntaxTokens =
    [
        "<<", ">>", "[", "]", "(", ")", "<", ">", "{", "}", "/", "\\", "%", "\n", "\r", " ", "\t", "\0",
        "/Type", "/Page", "/Pages", "/Kids", "/Count", "/Length", "/Filter", "/FlateDecode", "/Name#20With#23", "/#", "/#4",
        "(text)", "(nested (paren) \\) \\n \\101 \\", "<48656C6C6F>", "<4>", "<<>>", "[]",
        "0", "1", "-1", "2147483648", "-2147483649", "9999999999999999999999", "3.25", "-.5", "1e5", "+7", "..", "--1",
        "true", "false", "null", "R", "1 0 R", "obj", "endobj", "stream\n", "\nendstream", "xref", "trailer", "startxref", "%%EOF",
        "BT", "ET", "Tj", "TJ", "'", "\"", "Tf", "/F1 12 Tf", "Td", "TD", "Tm", "T*", "Tc", "Tw", "Tz", "TL", "Ts", "Tr",
        "q", "Q", "cm", "w", "J", "j", "M", "d", "ri", "i", "gs", "m", "l", "c", "v", "y", "h", "re", "S", "s", "f", "F", "f*",
        "B", "B*", "b", "b*", "n", "W", "W*", "CS", "cs", "SC", "SCN", "sc", "scn", "G", "g", "RG", "rg", "K", "k", "sh", "Do",
        "BI", "ID", "EI", "BMC", "BDC", "EMC", "MP", "DP", "BX", "EX", "d0", "d1", "/DeviceRGB", "/Pattern", "/Im1", "/GS1",
    ];

    /// <summary>The kinds of damage one edit does.</summary>
    private enum EditKind
    {
        /// <summary>Replaces one byte.</summary>
        Replace = 0,

        /// <summary>Removes a run of bytes.</summary>
        Remove = 1,

        /// <summary>Repeats a run of bytes.</summary>
        Repeat = 2,

        /// <summary>Cuts the file off.</summary>
        Truncate = 3,
    }

    /// <summary>Gets the time one input may take before the fuzz test calls it a hang.</summary>
    internal static TimeSpan InputBudget { get; } = TimeSpan.FromSeconds(InputBudgetSeconds);

    /// <summary>Gets a larger sample for combinations of properties, font programs or form settings. An explicit CsCheck iteration setting takes precedence.</summary>
    internal static long CombinedCases { get; } = Environment.GetEnvironmentVariable("CsCheck_Iter") is null ? ConfigurationSamples : Check.Iter;

    /// <summary>Gets random bytes of any length up to <see cref="MaximumBytes"/>.</summary>
    internal static Gen<byte[]> Bytes { get; } = Gen.Byte.Array[0, MaximumBytes];

    /// <summary>Gets a sequence of PDF tokens and broken tokens, which reaches deeper into a parser than random bytes.</summary>
    internal static Gen<byte[]> SyntaxSoup { get; } =
        Gen.OneOf(Gen.OneOf(SyntaxTokens), Gen.Int[-SoupNumberRange, SoupNumberRange].Select(static n => n.ToString(CultureInfo.InvariantCulture)))
            .Array[0, MaximumTokens]
            .Select(static tokens => Encoding.Latin1.GetBytes(string.Join(' ', tokens)));

    /// <summary>Gets random bytes, PDF token soup or a mix, so a fuzz test covers both shallow and deep paths.</summary>
    internal static Gen<byte[]> BytesOrSyntax { get; } = Gen.Frequency((1, Bytes), (SoupWeight, SyntaxSoup));

    /// <summary>Gets a generator of damaged copies of a document: bytes replaced, removed, repeated or cut off.</summary>
    /// <param name="source">The document to damage.</param>
    /// <returns>The generator.</returns>
    internal static Gen<byte[]> Damaged(byte[] source) =>
        Gen.Select(Gen.Enum<EditKind>(), Gen.Int[0, int.MaxValue], Gen.Int[1, MaximumEditLength], Gen.Byte)
            .Array[1, MaximumEdits]
            .Select(edits =>
            {
                var damaged = source;
                foreach (var (kind, position, length, value) in edits)
                {
                    if (damaged.Length == 0)
                    {
                        break;
                    }

                    damaged = Damage(damaged, kind, position % damaged.Length, length, value);
                }

                return damaged;
            });

    /// <summary>
    /// Runs an action that may reject its input. A <see cref="PdfException"/> is a rejection and passes; any other exception
    /// escapes and fails the sample. Returns nothing, so a sample built on it is never read as a predicate.
    /// </summary>
    /// <param name="action">The action.</param>
    internal static void RunAllowingRejection(Action action)
    {
        try
        {
            action();
        }
        catch (PdfException)
        {
            // The library's documented refusal of input it cannot read.
        }
    }

    /// <summary>Gets a token that is cancelled once an input has run for <see cref="InputBudget"/>.</summary>
    /// <returns>The token source; the caller disposes it.</returns>
    internal static CancellationTokenSource Budget() => new(InputBudget);

    /// <summary>Compares single-precision results at a tolerance below the smallest tested font coordinate step.</summary>
    /// <param name="actual">The observed value.</param>
    /// <param name="expected">The reference value.</param>
    /// <returns>Whether the absolute error is at most one millionth.</returns>
    internal static bool Near(float actual, float expected)
    {
        const float tolerance = 1e-6F;
        return MathF.Abs(actual - expected) <= tolerance;
    }

    /// <summary>Checks that a reader rejects malformed data with a format error.</summary>
    /// <param name="read">The operation on the malformed data.</param>
    /// <returns>Whether the operation reported a format error.</returns>
    internal static bool RejectsFormat(Action read)
    {
        try
        {
            read();
            return false;
        }
        catch (PdfException ex) when (ex.Error == PdfError.Format)
        {
            return true;
        }
    }

    /// <summary>Applies one edit to a copy of a document.</summary>
    /// <param name="source">The document.</param>
    /// <param name="kind">The kind of edit.</param>
    /// <param name="position">Where the edit starts, inside the document.</param>
    /// <param name="length">How many bytes the edit covers.</param>
    /// <param name="value">The replacement byte.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] source, EditKind kind, int position, int length, byte value)
    {
        length = Math.Min(length, source.Length - position);
        switch (kind)
        {
            case EditKind.Replace:
            {
                var replaced = (byte[])source.Clone();
                replaced[position] = value;
                return replaced;
            }

            case EditKind.Remove:
            {
                return [.. source.AsSpan(0, position), .. source.AsSpan(position + length)];
            }

            case EditKind.Repeat:
            {
                return [.. source.AsSpan(0, position + length), .. source.AsSpan(position)];
            }

            default:
            {
                return source[..position];
            }
        }
    }
}
