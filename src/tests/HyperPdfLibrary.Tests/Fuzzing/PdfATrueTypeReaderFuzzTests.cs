// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the TrueType metrics and PostScript names used by PDF/A font validation.</summary>
public sealed class PdfATrueTypeReaderFuzzTests
{
    /// <summary>The size of the PostScript table's fixed header.</summary>
    private const int HeaderBytes = 32;

    /// <summary>The largest metric array in a generated font.</summary>
    private const int MaxMetrics = 16;

    /// <summary>The valid name indexes in the mixed format-two table.</summary>
    private const int NamedGlyphs = 2;

    /// <summary>Missing optional headers fall back to metric counts and default units. Both metric tables are required.</summary>
    [Test]
    public void MetricsSurviveOptionalHeaderRemoval() =>
        Gen.Select(Gen.UShort.Array[0, MaxMetrics], Gen.Bool, Gen.OneOf(null, "hhea", "hmtx")).Sample(static (advances, headers, missing) =>
        {
            var declared = advances.Length + 1;
            var bytes = TrueTypeValidationFont.Create(advances, headers ? declared : null, null, missing);
            var parsed = PdfATrueTypeReader.TryRead(bytes, out var result);
            return parsed == (missing is null) && (!parsed || (result!.Advances.SequenceEqual(advances.Select(static width => (int)width))
                && result.GlyphCount == (headers ? declared : advances.Length) && result.UnitsPerEm == (headers ? TestFont.UnitsPerEm : PdfATrueTypeTables.DefaultUnitsPerEm)));
        });

    /// <summary>Format 2 can mix Macintosh names, custom Pascal strings and missing custom names.</summary>
    [Test]
    public void PostNamesResolveByIndex() =>
        Gen.Byte.Sample(static suffix =>
        {
            var name = Convert.ToHexString([suffix]);
            byte[] entries = [0, 0x03, 0, 0, 0x01, 0x02, 0x01, 0x03, (byte)name.Length, .. Encoding.ASCII.GetBytes(name)];
            var regular = TrueTypeValidationFont.Create([1], null, Post(0x00020000, entries), null);
            var empty = TrueTypeValidationFont.Create([1], null, Post(0x00020000, [0, 0]), null);
            return PdfATrueTypeReader.TryRead(regular, out var tables) && tables!.PostGlyphs.Count == NamedGlyphs
                && tables.PostGlyphs[".notdef"] == 0 && tables.PostGlyphs[name] == 1
                && PdfATrueTypeReader.TryRead(empty, out var noNames) && noNames!.PostGlyphs.Count == 0;
        });

    /// <summary>Format 2.5 offsets are signed and relative to each glyph index, while unsupported formats have no names.</summary>
    [Test]
    public void SignedPostOffsetsStayWithinTheMacintoshNames() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, known) =>
        {
            var data = TrueTypeValidationFont.Create([1], null, Post(known ? 0x00025000 : 0x00030000, [offset]), null);
            var parsed = PdfATrueTypeReader.TryRead(data, out var tables);
            return parsed == (!known || (sbyte)offset >= 0) && (!parsed || tables!.PostGlyphs.Count == (known ? 1 : 0));
        });

    /// <summary>Prefixes a post table's version and fixed fields.</summary>
    /// <param name="format">The fixed-point format version.</param>
    /// <param name="data">The glyph-name fields.</param>
    /// <returns>The table.</returns>
    private static byte[] Post(int format, byte[] data)
    {
        var header = new byte[HeaderBytes];
        BinaryPrimitives.WriteInt32BigEndian(header, format);
        return [.. header, .. data];
    }
}
