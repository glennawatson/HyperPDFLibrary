// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks updates against the PDF/A claim of the file they are added to.</summary>
public sealed class PdfSigningClaimFuzzTests
{
    /// <summary>The longest generated name of an update, or run of junk bytes.</summary>
    private const int LongestLabel = 8;

    /// <summary>The updates sampled; there are eighteen combinations.</summary>
    private const int ClaimSamples = 400;

    /// <summary>A file that meets the PDF/A level it claims, converted once.</summary>
    private static readonly Lazy<byte[]> Kept = new(Convert);

    /// <summary>The file an update is added to.</summary>
    private enum Claim
    {
        /// <summary>A file that meets the PDF/A level it claims.</summary>
        Kept = 0,

        /// <summary>A file that claims a level it does not meet.</summary>
        Unmet = 1,

        /// <summary>A file with no claim.</summary>
        None = 2,
    }

    /// <summary>Only an update that breaks a claim the file kept is refused.</summary>
    [Test]
    public void OnlyUpdatesThatBreakAKeptClaimAreRefused() =>
        Gen.Select(Gen.Enum<Claim>(), Gen.Enum<Claim>(), Gen.Bool, Gen.Char.AlphaNumeric.Array[1, LongestLabel]).Sample(
            static (before, after, signing, what) =>
            {
                var original = Pick(before);
                var updated = Pick(after);
                return Refused(original, updated, signing, new(what)) == (after == Claim.Unmet && before == Claim.Kept);
            },
            iter: ClaimSamples);

    /// <summary>A file that cannot be read back is skipped only when it is encrypted.</summary>
    [Test]
    public void UnreadableFilesAreNotedOrRefused() =>
        Gen.Select(Gen.Char.AlphaNumeric.Array[1, LongestLabel], Gen.Byte.Array[0, LongestLabel]).Sample(
            static (what, junk) =>
            {
                var locked = EncryptionTestFiles.Encrypt(
                    SignatureFixtures.Blank(),
                    new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = TestPasswords.Create(), OwnerPassword = TestPasswords.Create() },
                    false);
                List<string>? notes = null;
                PdfSigningVerification.CheckUpdate(locked, locked.Length, new(what), ref notes);
                try
                {
                    List<string>? ignored = null;
                    PdfSigningVerification.CheckUpdate(junk, 0, new(what), ref ignored);
                    return false;
                }
                catch (PdfException)
                {
                    return notes is { Count: 1 };
                }
            },
            iter: 1 + 1);

    /// <summary>Picks the file of one kind.</summary>
    /// <param name="claim">The kind.</param>
    /// <returns>The file.</returns>
    private static byte[] Pick(Claim claim) =>
        claim switch
        {
            Claim.Kept => Kept.Value,
            Claim.Unmet => WithoutFileIdentifier(Kept.Value),
            _ => SignatureFixtures.Blank(),
        };

    /// <summary>Checks one update.</summary>
    /// <param name="original">The file before the update.</param>
    /// <param name="after">The file with the update.</param>
    /// <param name="signing">Whether the update is said to hold a signature.</param>
    /// <param name="what">What an update without a signature adds.</param>
    /// <returns><see langword="true"/> when the update is refused.</returns>
    private static bool Refused(byte[] original, byte[] after, bool signing, string what)
    {
        using var written = PdfDocumentReader.Open(after, null);
        using var blank = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
        var plan = signing ? PdfSigningPlanner.Plan(blank, PdfSigningOptions.Default, null).Plan : null;
        List<string>? notes = null;
        try
        {
            PdfSigningVerification.CheckClaim(written, plan, what, original, original.Length, ref notes);
            return false;
        }
        catch (PdfSigningRefusedException)
        {
            return true;
        }
    }

    /// <summary>Renames the trailer's file identifier, which PDF/A requires, without moving a byte.</summary>
    /// <param name="file">A file that meets PDF/A.</param>
    /// <returns>A file that claims the level and no longer meets it.</returns>
    private static byte[] WithoutFileIdentifier(byte[] file)
    {
        byte[] copy = [.. file];
        var at = copy.AsSpan().LastIndexOf("/ID"u8);
        copy[at + 1] = (byte)'x';
        return copy;
    }

    /// <summary>Makes a file that meets PDF/A.</summary>
    /// <returns>The file.</returns>
    private static byte[] Convert()
    {
        using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
        using var output = new MemoryStream();
        _ = PdfAConverter.SaveAsPdfA(document, PdfALevel.PdfA2B, output);
        return output.ToArray();
    }
}
