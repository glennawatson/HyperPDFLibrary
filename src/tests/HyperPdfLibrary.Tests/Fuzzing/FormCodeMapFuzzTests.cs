// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reverse character lookups in byte, identity, Unicode and mixed-width form fonts.</summary>
public sealed class FormCodeMapFuzzTests
{
    /// <summary>The one-byte font fixture.</summary>
    private const string Simple = "Simple";

    /// <summary>The code above ASCII that maps to a two-byte character.</summary>
    private const int WideCode = 0x8140;

    /// <summary>The bytes of a wide code.</summary>
    private const int Pair = 2;

    /// <summary>The generated maps cover both stack and pooled search buffers.</summary>
    private const int LongText = 280;

    /// <summary>Searching twice returns the same encoding without treating absent characters or ligatures as single glyphs.</summary>
    [Test]
    public void LookupMatchesActualCodeWidths() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (longer, suffix) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            foreach (var encoding in new[] { Simple, "Identity-H", "UniJIS-UCS2-H", "UCS2-V", string.Empty })
            {
                var dictionary = new PdfDictionary(doc.Objects);
                if (encoding != Simple)
                {
                    dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type0));
                }

                if (encoding.Length != 0)
                {
                    dictionary.Set(KnownName.Encoding, PdfValue.FromName(doc.Objects.Names.Intern(encoding)));
                }

                var map = FormCodeMap.Create(new MixedFont(dictionary), doc.Objects.Names);
                var sample = $"{new string('A', longer ? LongText + suffix : 1)}\t\r\n日😀";
                map.Prepare(string.Empty, budget.Token);
                map.Prepare(sample, budget.Token);
                map.Prepare(sample, budget.Token);
                var unicode = encoding == "UniJIS-UCS2-H";
                var fixedWide = encoding == "Identity-H";
                var simple = encoding == Simple;
                if ((simple && map.UnitBytes != 1) || (map.UnitBytes == Pair) != (unicode || fixedWide)
                    || (map.UnitBytes == 0) != (!unicode && !fixedWide && !simple)
                    || !map.TryGetCode(new('A'), out var code) || code != new FormCode('A', unicode || fixedWide ? Pair : 1)
                    || map.TryGetCode(new(0x1f600), out _)
                    || map.TryGetCode(new('日'), out var wide) == simple
                    || (!simple && wide != new FormCode(unicode ? '日' : WideCode, Pair)))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A font with a single mixed-width lead byte and several kinds of Unicode mapping.</summary>
    /// <param name="dictionary">The font header.</param>
    /// <param name="hasQuestion">Whether this encoding includes a question mark.</param>
    internal sealed class MixedFont(PdfDictionary dictionary, bool hasQuestion = true) : PdfFont(dictionary)
    {
        /// <summary>Two-byte codes start after a reserved leading byte.</summary>
        private const int Lead = 0x81;

        /// <inheritdoc/>
        public override int ReadCode(ReadOnlySpan<byte> bytes, out int code)
        {
            if (bytes[0] != Lead)
            {
                code = bytes[0];
                return 1;
            }

            code = (Lead * (byte.MaxValue + 1)) + bytes[1];
            return bytes[1] == byte.MaxValue ? 0 : Pair;
        }

        /// <inheritdoc/>
        public override float GetWidth(int code) => 1;

        /// <inheritdoc/>
        public override PdfPath? GetOutline(int code) => null;

        /// <inheritdoc/>
        public override int GetUnicode(int code, Span<char> destination)
        {
            if (!hasQuestion && code == '?')
            {
                return 0;
            }

            if (code == 0)
            {
                "fi".CopyTo(destination);
                return Pair;
            }

            if (code > byte.MaxValue && code != WideCode)
            {
                return 0;
            }

            destination[0] = code switch { 1 => '\uD800', WideCode => '日', _ => (char)code };
            return 1;
        }
    }
}
