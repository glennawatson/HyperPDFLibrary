// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks graphics-state detection and the precedence of transfer functions in a conversion.</summary>
public sealed class Pdf20ConversionGraphicsFixesFuzzTests
{
    /// <summary>Unrecognized names are not known to preserve colours, even if all the array entries are names.</summary>
    [Test]
    public void NamedTransfersAreNotInterchangeable() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (array, identity) =>
        {
            var names = new PdfNameTable();
            var tally = new Pdf20ConversionTally(new(names));
            foreach (var spelling in new[] { "Identity", "Default", "Other" })
            {
                var value = PdfValue.FromName(names.Intern(spelling));
                var functions = new PdfArray(null);
                functions.Add(PdfValue.FromName(KnownName.Identity));
                functions.Add(value);
                var dictionary = new PdfDictionary(null);
                dictionary.Set(KnownName.TR, PdfValue.FromName(identity ? KnownName.Identity : KnownName.Normal));
                dictionary.Set(KnownName.TR2, array ? PdfValue.FromArray(functions) : value);
                PdfDictionary? copy = null;
                Pdf20ConversionGraphicsFixes.Fix(tally, dictionary, ref copy);
                if (spelling == "Other" ? copy is not null : copy is not { Count: 0 })
                {
                    return false;
                }
            }

            const int RemovableTransfers = 2;
            return tally.ColourTransfers == 1 && tally.TransferFunctions == RemovableTransfers;
        });

    /// <summary>A blend-mode list selects its first standard mode, falling back to Normal when none is supported.</summary>
    [Test]
    public void SelectsFirstUsableBlendMode() =>
        Gen.Bool.Sample(static includeStandard =>
        {
            var original = new PdfDictionary(null);
            var names = new PdfNameTable();
            var modes = new PdfArray(null);
            modes.Add(PdfValue.FromName(names.Intern("UnlistedMode"u8)));
            if (includeStandard)
            {
                modes.Add(PdfValue.FromName(KnownName.Multiply));
            }

            original.Set(KnownName.BM, PdfValue.FromArray(modes));
            var tally = new Pdf20ConversionTally(new(names));
            PdfDictionary? copy = null;
            Pdf20ConversionGraphicsFixes.Fix(tally, original, ref copy);
            return copy is not null && copy.IsName(KnownName.BM, includeStandard ? KnownName.Multiply : KnownName.Normal)
                && original.GetArray(KnownName.BM) == modes && tally.BlendModes == 1;
        });

    /// <summary>An array of identity transfer functions may be removed, but an array containing a function must be retained.</summary>
    [Test]
    public void TransferFunctionArraysAreChecked() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (identity, second, mask, group) =>
        {
            var functions = new PdfArray(null);
            functions.Add(PdfValue.FromName(KnownName.Identity));
            if (!identity)
            {
                functions.Add(PdfValue.FromDictionary(new(null)));
            }

            var original = new PdfDictionary(null);
            original.Set(second ? KnownName.TR2 : KnownName.TR, PdfValue.FromArray(functions));
            if (mask)
            {
                original.Set(KnownName.S, PdfValue.FromName(KnownName.Alpha));
            }

            if (group)
            {
                original.Set(KnownName.G, PdfValue.FromDictionary(new(null)));
            }

            var tally = new Pdf20ConversionTally(new(new PdfNameTable()));
            PdfDictionary? copy = null;
            Pdf20ConversionGraphicsFixes.Fix(tally, original, ref copy);
            var graphics = !mask && !group;
            return tally.ColourTransfers == (graphics && !identity ? 1 : 0) && tally.TransferFunctions == (graphics && identity ? 1 : 0)
                && (copy is not null) == (graphics && identity);
        });
}
