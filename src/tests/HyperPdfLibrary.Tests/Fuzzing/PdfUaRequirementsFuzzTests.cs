// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.PdfUa;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the clause and explanation returned for known and unknown PDF/UA requirements.</summary>
public sealed class PdfUaRequirementsFuzzTests
{
    /// <summary>Neither an invalid number nor the sentinel identifies a rule in either part.</summary>
    [Test]
    public void OnlyKnownRequirementsHaveDescriptions() =>
        Gen.Select(Gen.Int, Gen.Enum<PdfUaRequirement>()).Sample(static (number, known) =>
        {
            var requirement = (PdfUaRequirement)number;
            var valid = Enum.IsDefined(requirement) && requirement != PdfUaRequirement.None;
            var described = known != PdfUaRequirement.None;
            return PdfUaRequirements.Count == Enum.GetValues<PdfUaRequirement>().Length
                && (PdfUaRequirements.Clause(requirement).Length > 0) == valid && (PdfUaRequirements.Message(requirement).Length > 0) == valid
                && (PdfUaRequirements.Clause(requirement, PdfUaClaim.Part2).Length > 0) == valid
                && (PdfUaRequirements.Clause(known, PdfUaClaim.Part2).Length > 0) == described
                && PdfUaRequirements.Clause(known, PdfUaClaim.Part1) == PdfUaRequirements.Clause(known);
        });
}
