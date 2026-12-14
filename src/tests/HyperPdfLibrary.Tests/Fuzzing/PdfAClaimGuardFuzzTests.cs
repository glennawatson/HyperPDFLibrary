// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks claim preservation, repair and withdrawal for opened and unopened writer output.</summary>
public sealed class PdfAClaimGuardFuzzTests
{
    /// <summary>The largest claimed part sampled, past every part the standards define.</summary>
    private const int MaximumPart = 9;

    /// <summary>Password-protected writer output that cannot be reopened as an ordinary PDF/A file.</summary>
    private static readonly Lazy<byte[]> PasswordProtected = new(static () => Pdf2Documents.EncryptAes256(Pdf2Documents.CreateText(), "reader", RobustnessSeeds.OwnerPassword));

    /// <summary>The possible outcomes of checking generated writer output.</summary>
    private enum Disposition
    {
        /// <summary>The document has no claim.</summary>
        Unclaimed = 0,

        /// <summary>The original file meets its level.</summary>
        Valid = 1,

        /// <summary>A converted copy can meet the level.</summary>
        Repairable = 2,

        /// <summary>Preserving the claim is not possible.</summary>
        Removed = 3,
    }

    /// <summary>Output with no claim or a valid claim needs no rewrite; broken levels are repaired or removed.</summary>
    [Test]
    public void SavedBytesAndOpenedViewsReachTheSameDecision() =>
        Gen.Select(Gen.Enum<Disposition>(), Gen.Bool).Sample(static (expected, opened) =>
        {
            var file = FileFor(expected);
            using var doc = PdfDocumentReader.Open(file, null);
            using var budget = FuzzInputs.Budget();
            var outcome = opened ? PdfAClaimGuard.CheckOutput(doc, file, budget.Token) : PdfAClaimGuard.CheckOutput(doc.Objects, file, budget.Token);
            return Matches(doc, outcome, expected);
        });

    /// <summary>Asynchronous repair returns a conforming file and does not rewrite the document in memory.</summary>
    /// <returns>The generated checks.</returns>
    [Test]
    public Task AsyncSavePreservesTheSameInvariants() =>
        Gen.Select(Gen.Enum<Disposition>(), Gen.Bool).SampleAsync(static async (expected, opened) =>
        {
            var file = FileFor(expected);
            using var budget = FuzzInputs.Budget();
            using var doc = await PdfDocumentReader.OpenAsync(file, null, budget.Token);
            var outcome = opened ? await PdfAClaimGuard.CheckOutputAsync(doc, file, budget.Token) : await PdfAClaimGuard.CheckOutputAsync(doc.Objects, file, budget.Token);
            await Assert.That(Matches(doc, outcome, expected)).IsTrue();
        });

    /// <summary>Encrypted output is rejected at its original claimed level, but does not invent a claim for an ordinary document.</summary>
    [Test]
    public void PasswordProtectedOutputCannotKeepItsClaim() =>
        Gen.Bool.Sample(static claimed =>
        {
            var original = FileFor(claimed ? Disposition.Valid : Disposition.Unclaimed);
            using var document = PdfDocumentReader.Open(original, null);
            using var budget = FuzzInputs.Budget();
            var outcome = PdfAClaimGuard.CheckOutput(document.Objects, PasswordProtected.Value, budget.Token);
            return claimed ? outcome is { Check.Removed: true, Check.Problems.Length: 1, Check.Broken.Length: 1 } : outcome is null;
        });

    /// <summary>Only a password or certificate failure means a file is locked.</summary>
    [Test]
    public void OnlyMissingKeysMeanLocked() =>
        Gen.Select(Gen.Enum<PdfError>(), Gen.String).Sample(static (error, message) =>
            PdfAClaimRepairs.IsLocked(new(error, message)) == (error is PdfError.Password or PdfError.Certificate));

    /// <summary>A document about to be locked loses its claim, and one without a claim has nothing to remove.</summary>
    [Test]
    public void LockingRemovesOnlyAClaimThatIsThere() =>
        Gen.Enum<Disposition>().Sample(static expected =>
        {
            using var document = PdfDocumentReader.Open(FileFor(expected), null);
            var check = PdfAClaimGuard.RemoveFromLocked(document.Objects);
            return expected == Disposition.Unclaimed ? check is null : check is { Removed: true };
        });

    /// <summary>The asynchronous repair gives the encrypted-file refusal the clause for the requested level.</summary>
    /// <returns>The generated refusals.</returns>
    [Test]
    public Task UnreadableOutputNamesTheCorrectClause() =>
        Gen.Enum<PdfALevel>().SampleAsync(static async level =>
        {
            using var budget = FuzzInputs.Budget();
            var repair = await PdfAClaimRepairs.RepairAsync(PasswordProtected.Value, level, budget.Token);
            await Assert.That(repair.File).IsNull();
            await Assert.That(repair.Problems.Single().Clause).IsEqualTo(PdfARuleCatalog.EncryptionReference(PdfARuleCatalog.For(level)).Clause);
        });

    /// <summary>A save behind a password removes a claim of a level the standards define, and leaves other files alone.</summary>
    [Test]
    public void LockedOutputDropsOnlyRecognisedClaims() =>
        Gen.Select(Gen.Int[0, MaximumPart], Gen.Char['A', 'F']).Sample(static (part, conformance) =>
        {
            var packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
                + "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">"
                + $"<pdfaid:part>{part}</pdfaid:part><pdfaid:conformance>{conformance}</pdfaid:conformance></rdf:Description></rdf:RDF></x:xmpmeta>";
            using var document = StructureDocuments.Open("/Metadata 4 0 R", MiniPdf.Stream("/Type /Metadata /Subtype /XML", packet));
            var recognised = PdfALevels.FromClaim(PdfAClaimReading.ReadClaim(document.Objects)) is not null;
            var check = PdfAClaimGuard.RemoveFromLocked(document.Objects);
            return check is null ? !recognised : recognised && check.Removed && !PdfAClaimGuard.IsClaimed(document.Objects);
        });

    /// <summary>If the writer cannot edit the old packet, it refuses the save instead of claiming to have removed identification.</summary>
    [Test]
    public void RefusalRequiresAnEditableIdentificationPacket() =>
        Gen.OneOf(string.Empty, "/Metadata << >>", "/Metadata 4 0 R").Sample(static entry =>
        {
            using var budget = FuzzInputs.Budget();
            var broken = FileFor(Disposition.Removed);
            foreach (var metadata in new[] { "true", MiniPdf.Stream(string.Empty, "<damaged"), MiniPdf.Stream(string.Empty, "<noClaim/>") })
            {
                using var document = StructureDocuments.Open(entry, metadata);
                try
                {
                    _ = PdfAClaimGuard.CheckOutput(document.Objects, broken, budget.Token);
                    return false;
                }
                catch (PdfException exception) when (exception.Message.Contains("cannot be edited", StringComparison.Ordinal))
                {
                    continue;
                }
            }

            return true;
        });

    /// <summary>Builds output that exercises the selected decision.</summary>
    /// <param name="expected">The intended decision.</param>
    /// <returns>PDF file bytes.</returns>
    private static byte[] FileFor(Disposition expected) => expected switch
    {
        Disposition.Unclaimed => StructureDocuments.Build(string.Empty, string.Empty),
        Disposition.Valid => PdfAFixtures.Create(PdfAFixtureLevel.A2B),
        Disposition.Repairable => PdfAClaimGuardTests.RepairablePdfA2B(),
        _ => PdfAClaimGuardTests.UnrepairablePdfA2B(),
    };

    /// <summary>Checks that repairs keep the claim and removals include the reason.</summary>
    /// <param name="original">The writer's document.</param>
    /// <param name="outcome">The writer's decision.</param>
    /// <param name="expected">The generated case.</param>
    /// <returns>Whether the check and the resulting files agree.</returns>
    private static bool Matches(PdfDocument original, PdfAClaimOutcome? outcome, Disposition expected)
    {
        if (outcome is not { } result)
        {
            return expected == Disposition.Unclaimed && !PdfAClaimGuard.IsClaimed(original.Objects) && !PdfAClaimReading.ClaimsPdfAOrPdfUa(original.Objects);
        }

        return result.Repaired is { } file
            ? expected == Disposition.Repairable && ValidRepair(result.Check, file) && PdfAClaimGuard.IsClaimed(original.Objects)
            : ValidDecision(result.Check, expected) && PdfAClaimGuard.IsClaimed(original.Objects) != result.Check.Removed;
    }

    /// <summary>Checks the repair report and independently validates the replacement bytes.</summary>
    /// <param name="check">The writer's report.</param>
    /// <param name="file">The replacement PDF.</param>
    /// <returns>Whether the repair is complete.</returns>
    private static bool ValidRepair(PdfAClaimCheck check, byte[] file)
    {
        using var saved = PdfDocumentReader.Open(file, null);
        return check is { Repaired: true, Removed: false, Repairs.Length: > 0, Problems.Length: 0 } && PdfAValidator.Validate(saved)?.Passed == true;
    }

    /// <summary>Checks the report when no replacement bytes were returned.</summary>
    /// <param name="check">The writer's report.</param>
    /// <param name="expected">The expected validity of the original file.</param>
    /// <returns>Whether the report correctly kept or withdrew the claim.</returns>
    private static bool ValidDecision(PdfAClaimCheck check, Disposition expected) =>
        check is { Level: PdfALevel.PdfA2B, Repaired: false, Rewritten: false } && check.Removed == (expected == Disposition.Removed)
        && (check.Broken.Length > 0) == check.Removed && (check.Problems.Length > 0) == check.Removed;
}
