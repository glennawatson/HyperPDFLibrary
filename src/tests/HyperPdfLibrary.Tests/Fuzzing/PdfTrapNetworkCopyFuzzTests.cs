// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks what happens to trapped artwork when a page's annotations are copied.</summary>
public sealed class PdfTrapNetworkCopyFuzzTests
{
    /// <summary>The print and read-only flags required for a trap network.</summary>
    private const int RequiredFlags = 68;

    /// <summary>Flags on the source annotation that needs repair.</summary>
    private const int IncorrectFlags = 6;

    /// <summary>The null entry and square after the traps are filtered.</summary>
    private const int OtherEntries = 2;

    /// <summary>A copy fixes flags and ordering without changing the source, whether the copied annotation is direct or indirect.</summary>
    [Test]
    public void PreparedNetworksKeepTheirOtherAnnotations() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (first, wrongFlags, direct, reporting) =>
        {
            var appearance = wrongFlags ? "/F 6 /AP << /N << /Default 11 0 R >> >> /AS /Default" : TrapNetworkPdf.Appearance;
            var sample = new TrapNetworkSample($"{appearance} {TrapNetworkPdf.Tracking}", string.Empty, first, false);
            using var source = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
            using var target = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Copy traps");
            var sink = new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token);
            var page = PdfDocumentPages.GetPage(source, 0);
            var original = page.Dictionary.GetArray(KnownName.Annots)!;
            var prepared = original.Clone();
            var position = first ? 0 : original.Count - 1;
            if (direct)
            {
                prepared.SetAt(position, PdfValue.FromDictionary(original.GetDictionary(position)!));
            }

            var report = reporting ? new PdfPageEditReport() : null;
            var result = PdfTrapNetworkCopy.Prepare(sink, page, original, prepared, report);
            var network = result.GetDictionary(result.Count - 1)!;
            var expectedReports = first || wrongFlags ? 1 : 0;
            return result.Count == original.Count && network.IsName(KnownName.Subtype, KnownName.TrapNet)
                && original.GetDictionary(position)!.GetInt32(KnownName.F) == (wrongFlags ? IncorrectFlags : RequiredFlags)
                && (!direct || network.GetInt32(KnownName.F) == RequiredFlags)
                && (!reporting || (report!.TrapNetworks.Count == expectedReports && report.TrapNetworks.All(static item => item.Action == PdfTrapNetworkAction.Repaired)));
        });

    /// <summary>A lost tracked object or a dropped annotation invalidates the traps. A removed network is not put back.</summary>
    [Test]
    public void OmittedReferencesInvalidateTheNetwork() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (losePage, removeNetwork, reporting) =>
        {
            var sample = losePage
                ? new TrapNetworkSample($"{TrapNetworkPdf.Appearance} /Version [null 4 0 R 5 0 R 6 0 R 7 0 R 2 0 R] /AnnotStates [null /On]", string.Empty, false, false)
                : TrapNetworkPdf.Dated("D:2019");
            using var source = PdfDocumentReader.Open(TrapNetworkPdf.Build(sample), null);
            using var target = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            using var edit = PdfDocumentEditing.BeginEdit(target, "Filter traps");
            var sink = new PdfStoreImporter(edit, target.Objects, source.Objects, budget.Token);
            var page = PdfDocumentPages.GetPage(source, 0);
            var original = page.Dictionary.GetArray(KnownName.Annots)!;
            var prepared = new PdfArray(source.Objects);
            prepared.Add(default);
            prepared.Add(original.GetRaw(0));
            if (!removeNetwork)
            {
                prepared.Add(original.GetRaw(original.Count - 1));
            }

            var report = reporting ? new PdfPageEditReport() : null;
            var result = PdfTrapNetworkCopy.Prepare(sink, page, original, prepared, report);
            var problem = losePage ? PdfTrapNetworkProblems.ReferencesLost : PdfTrapNetworkProblems.AnnotationsChanged;
            return result.Count == OtherEntries && result.GetRaw(0).IsNull && result.GetRaw(1).AsReference().Number == TrapNetworkPdf.SquareObject
                && (!reporting || (removeNetwork ? report!.TrapNetworks.Count == 0 : (report!.TrapNetworks.Single().Problems & problem) != 0));
        });
}
