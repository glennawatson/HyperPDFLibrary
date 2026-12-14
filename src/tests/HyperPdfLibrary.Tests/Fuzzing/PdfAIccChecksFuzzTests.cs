// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent class, colour space, version and component requirements on ICC input profiles.</summary>
public sealed class PdfAIccChecksFuzzTests
{
    /// <summary>The first disallowed major version in PDF/A-1, also the number of components in RGB and Lab.</summary>
    private const int EarlyVersionLimit = 3;

    /// <summary>The first disallowed major version in PDF/A-2.</summary>
    private const int LaterVersionLimit = 5;

    /// <summary>The CMYK component count.</summary>
    private const int FourComponents = 4;

    /// <summary>The four permitted input classes can use any permitted space. Only PDF/A-1 checks the stream's component count.</summary>
    [Test]
    public void CheckHeaderFieldsIndependently() =>
        Gen.Select(
            Gen.OneOf(0U, PdfAIccProfiles.Printer, PdfAIccProfiles.Monitor, PdfAIccProfiles.Scanner, PdfAIccProfiles.ColourSpaceClass, uint.MaxValue),
            Gen.OneOf(0U, PdfAIccProfiles.Rgb, PdfAIccProfiles.Gray, PdfAIccProfiles.Cmyk, PdfAIccProfiles.Lab, uint.MaxValue),
            Gen.Int[-1, LaterVersionLimit],
            Gen.OneOf(Gen.Long[-1, LaterVersionLimit], Gen.Const(long.MaxValue)),
            Gen.Bool).Sample(static (device, space, version, components, early) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, early ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token));
            var count = components < 0 ? default : PdfValue.FromInteger(components);
            PdfAIccChecks.CheckInputProfile(state, new(device, space, version), count);
            var allowed = device is not (0 or uint.MaxValue) && space is not (0 or uint.MaxValue) && version < (early ? EarlyVersionLimit : LaterVersionLimit);
            var needed = space switch { PdfAIccProfiles.Gray => 1, PdfAIccProfiles.Cmyk => FourComponents, PdfAIccProfiles.Lab or PdfAIccProfiles.Rgb => EarlyVersionLimit, _ => int.MaxValue };
            return (state.Context.FailureOf(early ? PdfARule.IccInputProfilePdfA1 : PdfARule.IccInputProfile) is null) == allowed
                && (state.Context.FailureOf(PdfARule.IccProfileComponents) is null) == (!early || components == needed);
        });
}
