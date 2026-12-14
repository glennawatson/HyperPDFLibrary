// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks catalog metadata and the article threads that readers see after an edit.</summary>
public sealed class PdfDocumentCatalogFuzzTests
{
    /// <summary>The number of document samples for each property.</summary>
    private const int Samples = 100;

    /// <summary>The largest number of beads in a generated thread.</summary>
    private const int MaxBeads = 12;

    /// <summary>The PDF default certification level.</summary>
    private const int DefaultLevel = 2;

    /// <summary>The first certification reference wins; missing and unrelated references have no level.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CertificationReadsOnlyDocMdpReferences() =>
        Gen.Byte.SampleAsync(
            static async level =>
            {
                var value = level.ToString(CultureInfo.InvariantCulture);
                foreach (var parameters in new[] { string.Empty, $"/TransformParams << /P {value} >>" })
                {
                    using var document = StructureDocuments.Open(
                        $"/Perms << /DocMDP << /Reference [null << /TransformMethod /Other >> << /TransformMethod /DocMDP {parameters} >>] >> >>");
                    var permission = PdfDocumentCatalog.GetPermissions(document)!;
                    await Assert.That(permission.HasDocMdp).IsTrue();
                    await Assert.That(permission.DocMdpLevel).IsEqualTo(parameters.Length == 0 ? DefaultLevel : level);
                }

                foreach (var references in new[] { string.Empty, "/Reference [null << >>]" })
                {
                    using var document = StructureDocuments.Open($"/Perms << /DocMDP << {references} >> >>");
                    await Assert.That(PdfDocumentCatalog.GetPermissions(document)!.DocMdpLevel).IsNull();
                }
            },
            iter: Samples);

    /// <summary>Missing catalog entries do not create metadata, and a bead without a page has no page index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CatalogUsesDefaultsOnlyForMissingEntries() =>
        Gen.Byte.SampleAsync(
            static async components =>
            {
                using var document = StructureDocuments.Open(
                    "/Lang ( ) /Threads [null << /F << /P 1 >> >>] /OutputIntents [<< /DestOutputProfile 4 0 R >>]",
                    MiniPdf.Stream($"/N {components.ToString(CultureInfo.InvariantCulture)}", string.Empty));
                await Assert.That(PdfDocumentCatalog.GetLanguage(document)).IsNull();
                await Assert.That(PdfDocumentCatalog.GetPermissions(document)).IsNull();
                await Assert.That(PdfDocumentCatalog.GetPieceInfo(document)).IsEmpty();
                var intent = PdfDocumentCatalog.GetOutputIntents(document).Single();
                await Assert.That(intent.Subtype).IsEmpty();
                await Assert.That(intent.ComponentCount).IsEqualTo(components);
                await Assert.That(PdfDocumentCatalog.GetOutputIntents(document, PdfDocumentPages.GetPage(document, 0))).IsEmpty();
                var bead = PdfDocumentCatalog.GetThreads(document).Single().Beads.Single();
                await Assert.That(bead.PageIndex).IsEqualTo(-1);
                await Assert.That(bead.Bounds).IsNull();
            },
            iter: Samples);

    /// <summary>Reader and editor agree on the title and the order and rectangles of the beads.</summary>
    /// <param name="cancellationToken">Cancels page loads during the edit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ThreadEditsKeepReadingOrder(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[1, MaxBeads], Gen.Bool).SampleAsync(
            async (positions, titled) =>
            {
                var title = titled ? "Article" : null;
                var beads = positions.Select(static x => new PdfBead(0, new(x, 0, x + 1, 1))).ToArray();
                using var document = StructureDocuments.Open(string.Empty);
                var id = await PdfDocumentThreadEditing.AddThreadAsync(document, title, beads, cancellationToken);
                var thread = PdfDocumentCatalog.GetThreads(document).Single();
                await Assert.That(thread.Dictionary).IsSameReferenceAs(StructureDocuments.Dictionary(document, id.Number));
                await Assert.That(thread.Title).IsEqualTo(title);
                await Assert.That(thread.Beads.SequenceEqual(beads)).IsTrue();
                await Assert.That(await PdfDocumentThreadEditing.RemoveThreadAsync(document, 0, cancellationToken)).IsTrue();
                await Assert.That(PdfDocumentThreadEditing.RemoveThread(document, 0)).IsFalse();
                await Assert.That(PdfDocumentCatalog.GetThreads(document)).IsEmpty();
            },
            iter: Samples);

    /// <summary>Catalog and page metadata stay with their owners, even when an entry has the wrong type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task MetadataRetainsValuesAndOwners() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            static async (value, usePage) =>
            {
                var number = value.ToString(CultureInfo.InvariantCulture);
                var entries = $"/PieceInfo << /Application << /Private << >> >> /Ignore false >> /OutputIntents [null << /S /GTS_PDFX /Info ({number}) >>]";
                using var document = StructureDocuments.OpenPage(
                    $"/Lang (en) /Perms << /UR3 << >> >> /Legal << /Count {number} /Attestation (ok) >> {(usePage ? string.Empty : entries)}",
                    usePage ? entries : string.Empty);
                var page = PdfDocumentPages.GetPage(document, 0);
                var piece = (usePage ? PdfDocumentCatalog.GetPieceInfo(document, page) : PdfDocumentCatalog.GetPieceInfo(document)).Single();
                var intent = (usePage ? PdfDocumentCatalog.GetOutputIntents(document, page) : PdfDocumentCatalog.GetOutputIntents(document)).Single();
                var permissions = PdfDocumentCatalog.GetPermissions(document)!;
                await Assert.That(piece.Name).IsEqualTo("Application");
                await Assert.That(piece.LastModified).IsNull();
                await Assert.That(piece.Data).IsNotNull();
                await Assert.That(intent).IsEqualTo(new("GTS_PDFX", null, null, null, number, 0, null));
                await Assert.That(permissions.HasDocMdp).IsFalse();
                await Assert.That(permissions.DocMdpLevel).IsNull();
                await Assert.That(permissions.HasUsageRights).IsTrue();
                await Assert.That(permissions.Legal["Count"]).IsEqualTo(value);
                await Assert.That(permissions.Attestation).IsEqualTo("ok");
                await Assert.That(PdfDocumentCatalog.GetLanguage(document)).IsEqualTo("en");
            },
            iter: Samples);
}
