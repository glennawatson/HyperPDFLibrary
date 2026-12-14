// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the precedence and removal of platform-specific file names.</summary>
public sealed class Pdf20ConversionFileFixesFuzzTests
{
    /// <summary>Existing /F wins over DOS, Mac and Unix; otherwise the first available platform name wins.</summary>
    [Test]
    public void FileNamePrecedence() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (generic, dos, mac, unix, value) =>
        {
            var tally = new Pdf20ConversionTally(new(new PdfNameTable()));
            var original = new PdfDictionary(null);
            var platform = new[] { tally.Names.Dos, (PdfName)KnownName.Mac, (PdfName)KnownName.Unix };
            var selected = new[] { dos, mac, unix };
            var expected = default(PdfValue);
            for (var i = platform.Length - 1; i >= 0; i--)
            {
                if (!selected[i])
                {
                    continue;
                }

                expected = PdfValue.FromString([value, (byte)i]);
                original.Set(platform[i], expected);
            }

            if (generic)
            {
                expected = PdfValue.FromString([value]);
                original.Set(KnownName.F, expected);
            }

            PdfDictionary? copy = null;
            Pdf20ConversionFileFixes.Fix(tally, original, ref copy);
            var result = copy ?? original;
            return result.Get(KnownName.F) == expected && Array.TrueForAll(platform, key => !result.ContainsKey(key))
                && original.ContainsKey(KnownName.F) == generic && tally.FileNames == (dos || mac || unix ? 1 : 0);
        });

    /// <summary>Removing platform launch parameters only counts a missing file if neither /F nor the Windows file is usable.</summary>
    [Test]
    public void LaunchRetainsFile() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (windows, generic, nested, mac) =>
        {
            var tally = new Pdf20ConversionTally(new(new PdfNameTable()));
            var original = new PdfDictionary(null);
            var parameters = new PdfDictionary(null);
            original.Set(KnownName.S, PdfValue.FromName(KnownName.Launch));
            if (generic)
            {
                original.Set(KnownName.F, PdfValue.FromString("outer"u8.ToArray()));
            }

            if (nested)
            {
                parameters.Set(KnownName.F, PdfValue.FromString("inner"u8.ToArray()));
            }

            if (windows)
            {
                original.Set(KnownName.Win, PdfValue.FromDictionary(parameters));
            }

            if (mac)
            {
                original.Set(KnownName.Mac, PdfValue.FromDictionary(parameters));
            }

            PdfDictionary? copy = null;
            Pdf20ConversionFileFixes.Fix(tally, original, ref copy);
            var found = (copy ?? original).GetText(KnownName.F);
            var expected = windows && nested ? "inner" : null;
            if (generic)
            {
                expected = "outer";
            }

            return found == expected && tally.LaunchParameters == (windows || mac ? 1 : 0)
                && tally.LaunchWithoutFile == ((windows || mac) && expected is null ? 1 : 0);
        });

    /// <summary>A Mac parameter dictionary is removed as metadata, never moved into the file name.</summary>
    [Test]
    public void EmbeddedFileParametersDoNotBecomeAName() =>
        Gen.Bool.Sample(static mac =>
        {
            var tally = new Pdf20ConversionTally(new(new PdfNameTable()));
            var original = new PdfDictionary(null);
            original.Set(mac ? KnownName.Mac : KnownName.Unix, PdfValue.FromDictionary(new(null)));
            PdfDictionary? copy = null;
            Pdf20ConversionFileFixes.Fix(tally, original, ref copy);
            return copy is { Count: 0 } && original.Count == 1 && tally.FileNames == 1;
        });
}
