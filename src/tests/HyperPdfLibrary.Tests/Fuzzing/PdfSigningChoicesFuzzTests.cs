// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks choices made from signature field seeds before any file is signed.</summary>
public sealed class PdfSigningChoicesFuzzTests
{
    /// <summary>The first offered reason.</summary>
    private const string Review = "Review";

    /// <summary>A certification number below the listed levels.</summary>
    private const int BelowLevels = -1;

    /// <summary>A certification number above the listed levels.</summary>
    private const int AboveLevels = 4;

    /// <summary>The number of samples where many combinations matter.</summary>
    private const int Samples = 1000;

    /// <summary>An absent, empty or single-dot mandatory reason list prohibits recording a reason.</summary>
    [Test]
    public void EmptyMandatoryReasonsDoNotSelectAnElement() =>
        Gen.Select(Gen.OneOf(string.Empty, "/Reasons []", "/Reasons [(.)]", "/Reasons [(Review) (Approval)]"), Gen.Bool, Gen.OneOf(" ", Review, "Approval", "Other"))
            .Sample(
            static (entry, required, supplied) =>
            {
                var bytes = Encoding.ASCII.GetBytes($"<< /Ff {(required ? PdfSeedValues.ReasonsFlag : 0)} {entry} >>");
                using var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new());
                var seed = PdfSeedValueReader.Read(StoreParsing.ParseValueAt(store, 0).AsDictionary(), store.Names)!;
                var notes = new List<string>();
                var problems = new List<string>();
                var reason = PdfSigningChoices.ChooseReason(PdfSigningOptions.Default with { Reason = supplied }, seed, notes, problems);
                var argument = supplied == " " ? null : supplied;
                if (!required)
                {
                    return reason == argument && notes.Count == 0 && problems.Count == 0;
                }

                if (entry.Contains(Review, StringComparison.Ordinal))
                {
                    return reason == (argument ?? Review) && notes.Count == (argument is null ? 1 : 0) && problems.Count == (argument == "Other" ? 1 : 0);
                }

                return reason is null && notes.Count == (argument is null ? 0 : 1) && problems.Count == 0;
            },
            iter: Samples);

    /// <summary>The first listed supported format is the default. A required unsupported format is reported rather than silently accepted.</summary>
    [Test]
    public void FormatSelectionUsesTheFirstSupportedName() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Enum<PdfSignatureFormat>(), Gen.Bool).Sample(static (required, supported, cades, requested, choose) =>
        {
            var preferred = cades ? PdfSignatureFormat.CadesDetached : PdfSignatureFormat.Pkcs7Detached;
            PdfSignatureFormat[] listed = supported ? [PdfSignatureFormat.Unknown, preferred] : [PdfSignatureFormat.Unknown];
            var seed = new PdfSeedValues(required ? PdfSeedValues.SubFilterFlag : 0, null, listed, [], 0, [], false, -1, null, false, false, default, null, null);
            var problems = new List<string>();
            var options = PdfSigningOptions.Default with { Format = choose ? requested : null };
            var format = PdfSigningChoices.ChooseFormat(options, seed, problems);
            var valid = requested is PdfSignatureFormat.CadesDetached or PdfSignatureFormat.Pkcs7Detached;
            var explicitFormat = valid ? requested : PdfSignatureFormat.Pkcs7Detached;
            var defaultFormat = supported ? preferred : PdfSignatureFormat.Pkcs7Detached;
            var expected = choose ? explicitFormat : defaultFormat;
            var refused = choose ? !valid || (required && (!supported || requested != preferred)) : required && !supported;
            return format == expected && (problems.Count != 0) == refused;
        });

    /// <summary>A digest is usable only when this computer and the signing key both allow it.</summary>
    [Test]
    public void DigestsFollowTheSigningKey() =>
        Gen.Select(Gen.Enum<PdfDigestMethod>(), Gen.Enum<CertificateKeyAlgorithm>(), Gen.Bool).Sample(static (requested, algorithm, explicitDigest) =>
        {
            var key = algorithm == CertificateKeyAlgorithm.None ? CertificateKeyAlgorithm.Rsa : algorithm;
            var usable = key is CertificateKeyAlgorithm.Rsa or CertificateKeyAlgorithm.Ed25519 or CertificateKeyAlgorithm.P256;
            var certificate = PdfSignerCertificate.Read(SyntheticCertificates.Encode(CertificateShape.Complete with { Algorithm = key }));
            var problems = new List<string>();
            var options = PdfSigningOptions.Default with { Digest = explicitDigest ? requested : null };
            var chosen = PdfSigningChoices.ChooseDigest(options, null, certificate, problems);
            return explicitDigest
                ? chosen == requested && (requested != PdfDigestMethod.Sha1 || problems.Count == 1)
                : chosen == PdfDigestMethod.Sha256 && (problems.Count == 0) == usable;
        });

    /// <summary>A certification level outside the list is refused, and the field's level applies when none is asked for.</summary>
    [Test]
    public void CertificationFollowsTheField()
    {
        var level = Gen.Int[BelowLevels, AboveLevels].Select(static value => (PdfMdpPermission)value);
        Gen.Select(level, Gen.Int[BelowLevels, AboveLevels], Gen.Bool).Sample(Certifies, iter: Samples);
    }

    /// <summary>A digest this computer cannot compute is never usable.</summary>
    [Test]
    public void MissingDigestsAreExplained() =>
        Gen.Select(Gen.Enum<CmsDigestStatus>(), Gen.Enum<PdfDigestMethod>()).Sample(
            static (status, digest) => (PdfSigningChoices.DigestProblem(digest, null, status) is null)
                == (status == CmsDigestStatus.Available && PdfSigningDigests.ToCms(digest) != CmsDigestAlgorithm.Unknown),
            iter: Samples);

    /// <summary>Every broken curve rule is explained.</summary>
    [Test]
    public void BrokenCurveRulesAreExplained() =>
        Gen.Select(Gen.Enum<CmsSignatureStatus>(), Gen.Enum<PdfDigestMethod>()).Sample(
            static (rule, digest) => (PdfSigningChoices.CurveProblem(rule, digest) is null) == (rule == CmsSignatureStatus.Valid),
            iter: Samples);

    /// <summary>Every signature format has a name.</summary>
    [Test]
    public void FormatsHaveNames() =>
        Gen.Enum<PdfSignatureFormat>().Sample(static format => PdfSigningChoices.FormatName(format).Length > 0);

    /// <summary>A required digest list governs explicit choices and cannot make a forbidden digest usable.</summary>
    [Test]
    public void DigestChoiceHonoursTheFieldAndSigningPolicy() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(PdfDigestMethod.Sha256, PdfDigestMethod.Sha384, PdfDigestMethod.Sha1)).Sample(static (required, supported, explicitDigest, requested) =>
        {
            PdfDigestMethod[] listed = supported ? [PdfDigestMethod.Sha1, PdfDigestMethod.Sha384] : [PdfDigestMethod.Sha1];
            var seed = new PdfSeedValues(required ? PdfSeedValues.DigestMethodFlag : 0, null, [], listed, 0, [], false, -1, null, false, false, default, null, null);
            var problems = new List<string>();
            var options = PdfSigningOptions.Default with { Digest = explicitDigest ? requested : null };
            var chosen = PdfSigningChoices.ChooseDigest(options, seed, null, problems);
            var defaultDigest = supported ? PdfDigestMethod.Sha384 : PdfDigestMethod.Sha256;
            var expected = explicitDigest ? requested : defaultDigest;
            var refused = explicitDigest ? requested == PdfDigestMethod.Sha1 || (required && !listed.Contains(requested)) : required && !supported;
            return chosen == expected && (problems.Count > 0) == refused;
        });

    /// <summary>Chooses one certification and compares it with the rules.</summary>
    /// <param name="requested">The level the options ask for.</param>
    /// <param name="mdp">The field's level.</param>
    /// <param name="seeded">Whether the field has seed values.</param>
    /// <returns><see langword="true"/> when the choice follows the rules.</returns>
    private static bool Certifies(PdfMdpPermission requested, int mdp, bool seeded)
    {
        var seed = seeded ? new PdfSeedValues(0, null, [], [], 0, [], false, mdp, null, false, false, default, null, null) : null;
        var notes = new List<string>();
        var problems = new List<string>();
        var chosen = PdfSigningChoices.ChooseCertification(PdfSigningOptions.Default with { Certification = requested }, seed, notes, problems);
        if (requested is < PdfMdpPermission.None or > PdfMdpPermission.AnnotateFormFillAndSign)
        {
            return chosen == PdfMdpPermission.None && problems.Count == 1;
        }

        return !seeded || mdp < 0
            ? chosen == requested && problems.Count == 0
            : FollowsField(requested, mdp, chosen, notes.Count, problems.Count);
    }

    /// <summary>Compares a choice made against a field that names a level.</summary>
    /// <param name="requested">The level the options ask for.</param>
    /// <param name="mdp">The field's level.</param>
    /// <param name="chosen">The level chosen.</param>
    /// <param name="notes">The number of notes.</param>
    /// <param name="problems">The number of problems.</param>
    /// <returns><see langword="true"/> when the choice follows the field.</returns>
    private static bool FollowsField(PdfMdpPermission requested, int mdp, PdfMdpPermission chosen, int notes, int problems)
    {
        var wanted = Enum.IsDefined((PdfMdpPermission)mdp) ? (PdfMdpPermission)mdp : PdfMdpPermission.None;
        return requested == PdfMdpPermission.None
            ? chosen == wanted && problems == 0 && notes == (wanted == PdfMdpPermission.None ? 0 : 1)
            : chosen == requested && problems == (requested == wanted ? 0 : 1);
    }
}
