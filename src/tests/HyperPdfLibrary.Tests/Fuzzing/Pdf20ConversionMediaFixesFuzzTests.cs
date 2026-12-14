// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the old print-field check states and their exact new spelling.</summary>
public sealed class Pdf20ConversionMediaFixesFuzzTests
{
    /// <summary>Known lower-case names are converted, but other attribute owners and unknown names keep their original data.</summary>
    [Test]
    public void PrintFieldStatesAreCaseSensitive()
    {
        using var document = PdfDocumentReader.Open(Pdf20TestPdf.Plain(), null);
        var names = document.Objects.Names;
        var keys = new Pdf20ConversionNames(names);
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            (owned, print) =>
            {
                foreach (var spelling in new[] { "on", "off", "neutral", "On", "custom", string.Empty })
                {
                    var original = new PdfDictionary(owned ? document.Objects : null);
                    original.Set(KnownName.O, PdfValue.FromName(print ? keys.PrintField : KnownName.Page));
                    if (spelling.Length != 0)
                    {
                        original.Set(keys.Checked, PdfValue.FromName(names.Intern(spelling)));
                    }

                    var tally = new Pdf20ConversionTally(keys);
                    PdfDictionary? copy = null;
                    Pdf20ConversionMediaFixes.Fix(tally, original, ref copy);
                    var changed = owned && print && spelling is "on" or "off" or "neutral";
                    if (changed != (copy is not null) || tally.PrintFields != (changed ? 1 : 0))
                    {
                        return false;
                    }

                    if (copy is not null && names.GetString(copy.GetName(keys.Checked)) != char.ToUpperInvariant(spelling[0]) + spelling[1..])
                    {
                        return false;
                    }
                }

                return true;
            },
            threads: 1);
    }
}
