// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks name collisions for both text string keys and uninterpreted font resource names.</summary>
public sealed class PdfCarryTextFuzzTests
{
    /// <summary>Text suffixes follow the decoded characters, including when a lenient reader accepts little-endian text.</summary>
    [Test]
    public void DuplicateTextNamesRemainReadable() =>
        Gen.Select(Gen.OneOf(string.Empty, "Résumé", "日本語"), Gen.Byte, Gen.Bool).Sample(static (prefix, suffix, odd) =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"{prefix}{suffix}");
            IEnumerable<byte[]> names =
            [
                PdfText.Encode(text),
                PdfText.EncodeUtf8(text),
                [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(text)],
                [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)],
            ];
            foreach (var bytes in names)
            {
                var name = odd && bytes is [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..] ? bytes.Append((byte)1).ToArray() : bytes;
                var used = new HashSet<string>(StringComparer.Ordinal) { $"{text}_1" };
                if (!ReferenceEquals(PdfCarryText.Unique(name, used), name) || PdfCarryText.Key(PdfCarryText.Unique(name, used)) != $"{text}_2")
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Bytes that only half match a byte order mark are renamed as ordinary text.</summary>
    [Test]
    public void HalfAByteOrderMarkIsOrdinaryText() =>
        Gen.Select(Gen.Bool, Gen.Byte).Where(static pair => pair is not ((true, 0xFF) or (false, 0xFE))).Sample(static (first, letter) =>
        {
            byte[] name = [first ? (byte)0xFE : (byte)0xFF, letter, 0];
            var used = new HashSet<string>(StringComparer.Ordinal) { PdfCarryText.Key(name) };
            return PdfCarryText.Unique(name, used).AsSpan().StartsWith(name);
        });

    /// <summary>Unlike field names, font resource names are bytes even if they start with a byte order mark.</summary>
    [Test]
    public void FontResourceNamesKeepEveryOriginalByte() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            byte[] name = [0xFE, 0xFF, .. bytes];
            var renamed = PdfCarryText.WithSuffix(name, 1);
            return renamed.AsSpan(0, name.Length).SequenceEqual(name) && renamed.AsSpan(name.Length).SequenceEqual("_1"u8);
        });
}
