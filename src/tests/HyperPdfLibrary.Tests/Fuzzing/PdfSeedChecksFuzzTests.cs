// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that required signature-field settings refuse a nonmatching plan and advisory settings do not.</summary>
public sealed class PdfSeedChecksFuzzTests
{
    /// <summary>A certificate restriction applies only once the signing identity actually supplies its certificate.</summary>
    [Test]
    public void PreviewDefersChecksUntilTheCertificateIsKnown()
    {
        using var certificate = EcSignatures.Certificate("p521.crt");
        var der = certificate.RawData;
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample((constrained, identified, supplied, acceptable) =>
        {
            var constraints = new PdfSeedCertificate(PdfSeedCertificate.SubjectFlag, acceptable ? [der] : [[]], [], [], [], []);
            var seed = new PdfSeedValues(0, null, [], [], 0, [], false, -1, null, false, false, default, null, constrained ? constraints : null);
            var identity = identified ? new PdfSignerIdentity(supplied ? [der] : [], PdfSignatureAlgorithm.Ecdsa) : null;
            var problems = new List<string>();
            var notes = new List<string>();
            PdfSeedChecks.Check(seed, PdfSigningOptions.Default, identity, problems, notes);
            return problems.Count == (constrained && identified && supplied && !acceptable ? 1 : 0) && notes.Count == 0;
        });
    }

    /// <summary>Every missing mandatory capability contributes a refusal; each requested preference contributes a note instead.</summary>
    [Test]
    public void MandatorySettingsAreNotMerelyNotes() =>
        Gen.Select(Gen.Int, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (flags, requested, named, requiredTimestamp) =>
        {
            const string Address = "https://example.test/stamp";
            var filter = named ? "LocalHandler" : null;
            var url = named ? Address : null;
            var version = PdfSeedValues.SupportedVersion + (requested ? 1 : 0);
            var seed = new PdfSeedValues(flags, filter, [], [], version, [], false, -1, url, requiredTimestamp, requested, default, named ? "Stamp" : null, null);
            var problems = new List<string>();
            var notes = new List<string>();
            PdfSeedChecks.Check(null, PdfSigningOptions.Default, null, problems, notes);
            PdfSeedChecks.Check(seed, PdfSigningOptions.Default, null, problems, notes);
            var expectedProblems = 0;
            var expectedNotes = 0;
            if (named && (flags & PdfSeedValues.FilterFlag) != 0)
            {
                expectedProblems++;
            }

            if (requested && (flags & PdfSeedValues.VersionFlag) != 0)
            {
                expectedProblems++;
            }

            Count(requested, (flags & PdfSeedValues.RevocationFlag) != 0);
            Count(named, (flags & PdfSeedValues.AppearanceFilterFlag) != 0);
            Count(named || requiredTimestamp, requiredTimestamp);
            return problems.Count == expectedProblems && notes.Count == expectedNotes;

            void Count(bool applies, bool mandatory)
            {
                if (!applies)
                {
                    return;
                }

                expectedProblems += mandatory ? 1 : 0;
                expectedNotes += mandatory ? 0 : 1;
            }
        });
}
