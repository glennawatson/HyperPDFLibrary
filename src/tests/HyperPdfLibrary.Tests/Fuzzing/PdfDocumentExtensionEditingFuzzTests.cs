// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Extensions;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that catalog declarations preserve the version, level, URL and revision after merging and saving.</summary>
public sealed class PdfDocumentExtensionEditingFuzzTests
{
    /// <summary>The first PDF 2.0 base version spelling.</summary>
    private const string Modern = "2.0";

    /// <summary>A base version that allows a single declaration dictionary.</summary>
    private const string Older = "1.7";

    /// <summary>The generated declaration count.</summary>
    private const int Samples = 32;

    /// <summary>A revision-only update is visible and undoable, and an identical declaration does not add another entry.</summary>
    [Test]
    public void DeclarationsRoundTripTheirMetadata() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (modern, iso, level) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var prefix = iso ? "ISO_" : "EXT";
                var extension = new PdfDeveloperExtension(prefix, modern ? Modern : Older, level, null);
                var changed = extension with { Revision = ":2024", Url = "https://example.test/p" };
                var revised = changed with { Revision = ":2025" };
                if (!PdfDocumentExtensionEditing.Declare(doc, extension) || PdfDocumentExtensionEditing.Declare(doc, extension)
                    || !PdfDocumentExtensionEditing.Declare(doc, changed) || !PdfDocumentExtensionEditing.Declare(doc, revised))
                {
                    return false;
                }

                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                return PdfDocumentExtensionDeclarations.GetDeveloperExtensions(saved).Single() == revised
                    && PdfDocumentExtensionEditing.GetExtensionLevel(saved, prefix) == level && PdfDocumentExtensionEditing.GetExtensionLevel(saved, "other") == 0
                    && !PdfDocumentExtensionEditing.Declare(doc, revised) && PdfDocumentEditing.Undo(doc)
                    && PdfDocumentExtensionDeclarations.GetDeveloperExtensions(doc).Single() == changed;
            },
            iter: Samples);

    /// <summary>Malformed and mixed declarations do not hide valid entries or erase an unrelated prefix when replaced.</summary>
    [Test]
    public void MixedArrayDeclarationsPreserveUnrelatedLevels() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (level, asName) =>
        {
            using var doc = StructureDocuments.OpenPage(
                $"/CustomCatalog 0 /Extensions << /EXT [null << /BaseVersion {(asName ? "/1.7" : "(1.7)")} /ExtensionLevel 0 >> << >>] /OTHER 5 >>",
                "/CustomPage 1");
            var declared = PdfDocumentExtensionDeclarations.GetDeveloperExtensions(doc);
            var entries = PdfDocumentExtensionDeclarations.FindUnknownEntries(doc);
            var pageEntries = PdfDocumentExtensionDeclarations.FindUnknownEntries(doc, PdfDocumentPages.GetPage(doc, 0));
            var next = new PdfDeveloperExtension("EXT", Modern, level + 1, string.Empty);
            return Array.Exists(declared, static entry => entry.BaseVersion == Older) && Array.Exists(declared, static entry => entry.BaseVersion.Length == 0)
                && Array.Exists(entries, static entry => entry.Key == "CustomCatalog") && Array.Exists(pageEntries, static entry => entry.Key == "CustomPage")
                && PdfDocumentExtensionEditing.Declare(doc, next) && !PdfDocumentExtensionEditing.Declare(doc, next)
                && PdfDocumentExtensionEditing.GetExtensionLevel(doc, next.Prefix) == next.ExtensionLevel;
        });

    /// <summary>A prefix that cannot be written as one name or an invalid level or version is refused before changing the catalog.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task InvalidDeclarationsDoNotChangeTheVersion() =>
        Gen.Byte.SampleAsync(
            static async extra =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var header = PdfDocumentVersioning.GetHeaderVersion(doc);
                var valid = new PdfDeveloperExtension("EXT", Older, 1, null);
                string[] prefixes = [string.Empty, "a b", new string('x', PdfLimits.MaxNameLength + 1 + extra)];
                foreach (var prefix in prefixes)
                {
                    await Assert.That(() => PdfDocumentExtensionEditing.Declare(doc, valid with { Prefix = prefix })).Throws<ArgumentException>();
                }

                await Assert.That(() => PdfDocumentExtensionEditing.Declare(doc, valid with { BaseVersion = "invalid" })).Throws<ArgumentException>();
                await Assert.That(() => PdfDocumentExtensionEditing.Declare(doc, valid with { ExtensionLevel = -1 })).Throws<ArgumentException>();
                await Assert.That(() => PdfDocumentVersioning.RaiseVersion(doc, default)).Throws<ArgumentException>();
                await Assert.That(PdfDocumentVersioning.GetVersion(doc)).IsEqualTo(header);
                await Assert.That(PdfDocumentVersioning.RaiseVersion(doc, PdfVersion.Pdf20)).IsEqualTo(header < PdfVersion.Pdf20);
                await Assert.That(PdfDocumentVersioning.RaiseVersion(doc, header)).IsFalse();
            },
            iter: Samples);
}
