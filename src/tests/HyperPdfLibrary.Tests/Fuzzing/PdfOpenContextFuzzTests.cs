// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks document-owned and shared scratch lifetimes and the repair log a caller reads.</summary>
public sealed class PdfOpenContextFuzzTests
{
    /// <summary>The message shared by the repeated repair reports.</summary>
    private const string RepairMessage = "Rebuilt";

    /// <summary>Each open context closes only its own pools, including when the pool is requested after close.</summary>
    [Test]
    public void OnlyOwnedPoolsClose() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (shared, before, services) =>
        {
            var pools = new ScratchPools();
            var drawing = shared || services ? new PdfDrawingServices(new()) { SharedScratchPools = shared ? pools : null } : null;
            var context = new PdfOpenContext(null, drawing, CancellationToken.None);
            var original = before ? context.ScratchPools : null;
            context.CloseScratchPools();
            var current = context.ScratchPools;
            var selected = context.DrawingServices;
            return current == (original ?? current) && (current == pools) == shared && current.IsClosed != shared
                && context.DrawingServices == selected && (drawing is null || selected == drawing);
        });

    /// <summary>Repeated reports reach the sink on every occurrence, but appear only once in each snapshot.</summary>
    [Test]
    public void SnapshotsPreserveFirstOccurrenceAndSeparateRepairs() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (number, includeLimit) =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            var sink = new List<PdfDiagnostic>();
            var context = new PdfOpenContext(sink.Add, null, CancellationToken.None);
            store.Context = context;
            if (context.Snapshot().Length != 0 || StoreRepairs.HasRepairs(store))
            {
                return false;
            }

            // A reader can see the new lock before the first reporting thread acquires it.
            _ = context.CreateGate();
            if (context.Snapshot().Length != 0)
            {
                return false;
            }

            if (includeLimit)
            {
                PdfOpenContext.Report(context, PdfDiagnosticCode.UnknownFilter, "Filter", number, number);
            }

            PdfOpenContext.Report(context, PdfDiagnosticCode.XrefRebuilt, RepairMessage, number, number);
            PdfOpenContext.Report(context, PdfDiagnosticCode.XrefRebuilt, RepairMessage, number, number);
            var all = StoreRepairs.GetDiagnostics(store);
            var repairs = StoreRepairs.GetRepairs(store);
            using var lifetime = new CancellationTokenSource();
            context.CompleteOpen(lifetime.Token);
            return context.CancellationToken == lifetime.Token && all.SequenceEqual(sink.Distinct()) && sink.Count == all.Length + 1
                && StoreRepairs.HasRepairs(store) && repairs.Single() == new PdfDiagnostic(PdfDiagnosticCode.XrefRebuilt, RepairMessage, number, number);
        });
}
