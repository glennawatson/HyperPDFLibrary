// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which saves are refused for reproducibility or a PDF MAC, and which requirements a save drops.</summary>
public sealed class PdfSaveRefusalFuzzTests
{
    /// <summary>The number of generated combinations.</summary>
    private const int Samples = 64;

    /// <summary>The most requirements a catalog lists.</summary>
    private const int MaxRequirements = 4;

    /// <summary>How many of the requirement entries name a feature the file does not have.</summary>
    private const int DroppedKinds = 3;

    /// <summary>A salt of the wrong length.</summary>
    private const int ShortSalt = 4;

    /// <summary>The requirement entries, of which only the absent features' ones are dropped.</summary>
    private static readonly string[] Requirements =
    [
        "<< /Type /Requirement /S /Collection >>",
        "<< /Type /Requirement /S /Attachment >>",
        "<< /Type /Requirement /S /DigSig >>",
        "<< /Type /Requirement /S /U3D >>",
        "<< /Type /Requirement >>",
        "7",
    ];

    /// <summary>The kinds of source a reproducible save is asked about.</summary>
    private enum Protection
    {
        /// <summary>Not encrypted.</summary>
        Open = 0,

        /// <summary>Encrypted with AES.</summary>
        Encrypted = 1,

        /// <summary>Encrypted with AES and protected by a PDF MAC.</summary>
        Sealed = 2,
    }

    /// <summary>A reproducible save is refused exactly when it would need random bytes.</summary>
    [Test]
    public void ReproducibleSavesNeedNoRandomBytes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Protection.Open, Protection.Encrypted, Protection.Sealed)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (protection, reproducible, encrypt, remove) =>
            {
                using var store = StoreOpening.Open(Protected(protection), AesGcmPdf.UserPassword);
                var options = PdfCompactOptions.Classic with
                {
                    Reproducible = reproducible,
                    RemoveEncryption = remove && !encrypt,
                    Encryption = encrypt ? new() { UserPassword = AesGcmPdf.OwnerPassword } : null,
                };
                var refused = reproducible && (encrypt || (!remove && protection != Protection.Open));
                return !reproducible || Refused(store, options) == refused;
            },
            iter: Samples);

    /// <summary>A document that needs a PDF MAC cannot be linearized.</summary>
    [Test]
    public void SealedFilesCannotBeLinearized() =>
        Gen.Bool.Sample(
            static sealedFile =>
            {
                using var store = StoreOpening.Open(Protected(sealedFile ? Protection.Sealed : Protection.Open), AesGcmPdf.UserPassword);
                try
                {
                    PdfMacSeal.ThrowIfNeeded(store, "Linearizing");
                    return !sealedFile;
                }
                catch (PdfException exception)
                {
                    return sealedFile && exception.Error == PdfError.Security;
                }
            },
            iter: MaxRequirements);

    /// <summary>A PDF MAC cannot be made without a full length key derivation salt and a new enough encryption.</summary>
    [Test]
    public void BrokenSaltsStopTheSave() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (version, missing) =>
            {
                using var store = StoreOpening.Open(Protected(Protection.Sealed), AesGcmPdf.UserPassword);
                var encrypt = store.Trailer.GetDictionary(KnownName.Encrypt)!;
                var salt = store.Names.Intern("KDFSalt"u8);
                if (version)
                {
                    encrypt.Set(KnownName.V, PdfValue.FromInteger(1));
                }
                else if (missing)
                {
                    _ = encrypt.Remove(salt);
                }
                else
                {
                    encrypt.Set(salt, PdfValue.FromString(new byte[ShortSalt]));
                }

                _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
                try
                {
                    _ = PdfIncrementalWriter.Save(store);
                    return false;
                }
                catch (PdfException exception)
                {
                    return exception.Error == PdfError.Security;
                }
            },
            iter: Samples);

    /// <summary>A save after an edit drops the requirements the file no longer needs, and keeps the rest.</summary>
    [Test]
    public void UnneededRequirementsAreDropped() =>
        Gen.Select(Gen.Int[0, Requirements.Length - 1].Array[0, MaxRequirements], Gen.Bool, Gen.Bool).Sample(
            static (entries, edited, direct) =>
            {
                var list = string.Join(' ', entries.Select(static entry => Requirements[entry]));
                var file = MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /Requirements [{list}] >>",
                    "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>");
                using var store = StoreOpening.Open(file, null);
                if (direct)
                {
                    using var edit = StoreTransactions.BeginTransaction(store, "Inline the catalog");
                    edit.SetTrailerEntry(KnownName.Root, PdfValue.FromDictionary(store.Catalog.Clone()));
                    edit.Commit();
                }

                if (edited)
                {
                    _ = StoreEditing.Add(store, PdfValue.FromInteger(1));
                }

                var report = new PdfSaveReport();
                PdfRequirementsGuard.Apply(store, report, CancellationToken.None);
                var expected = edited && !direct ? entries.Count(static entry => entry < DroppedKinds) : 0;
                var left = store.Catalog.GetArray(store.Names.Intern("Requirements"u8));
                return report.Requirements.Count == expected && (left?.Count ?? 0) == entries.Length - expected;
            },
            iter: Samples);

    /// <summary>Builds a source with one kind of protection.</summary>
    /// <param name="protection">The protection.</param>
    /// <returns>The file.</returns>
    private static byte[] Protected(Protection protection)
    {
        if (protection == Protection.Sealed)
        {
            return MacPdf.Create(MacProtection.Standard(false, MacProtection.MacRequired), MacToken.Sha256, true);
        }

        var file = TestPdf.Create(1);
        if (protection == Protection.Open)
        {
            return file;
        }

        using var store = StoreOpening.Open(file, null);
        var options = PdfCompactOptions.Classic with { Encryption = new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = AesGcmPdf.UserPassword } };
        return PdfCompactWriter.Save(store, options);
    }

    /// <summary>Gets whether a save is refused for security reasons.</summary>
    /// <param name="store">The document.</param>
    /// <param name="options">How to save.</param>
    /// <returns>Whether it was refused.</returns>
    private static bool Refused(PdfObjectStore store, in PdfCompactOptions options)
    {
        try
        {
            _ = PdfCompactWriter.Save(store, options);
            return false;
        }
        catch (PdfException exception)
        {
            return exception.Error == PdfError.Security;
        }
    }
}
