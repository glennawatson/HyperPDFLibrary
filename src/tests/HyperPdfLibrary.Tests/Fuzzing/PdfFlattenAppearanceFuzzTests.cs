// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how shared, missing and malformed normal appearances are selected for flattening.</summary>
public sealed class PdfFlattenAppearanceFuzzTests
{
    /// <summary>The two named button states.</summary>
    private const string On = "/Yes";

    /// <summary>The off state of the button.</summary>
    private const string Off = "/Off";

    /// <summary>A bad overlay cannot silently disappear from a flattened drawing or leave a reserved primary stream behind.</summary>
    [Test]
    public void BothGeneratedFormsMustHaveUsableBounds() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (good, hasOverlay, goodOverlay) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Validate two-part drawing");
            using var budget = FuzzInputs.Budget();
            var session = new PdfFlattenSession(doc, edit, PdfFlattenOptions.Default, budget.Token);
            var bounds = new PdfRectangle(0, 0, 1, 1);
            var usable = new PdfDictionary(doc.Objects);
            usable.Set(KnownName.BBox, PdfValue.FromArray(bounds.ToArray(doc.Objects)));
            var valid = new PdfStream(usable, []);
            var invalid = new PdfStream(new(doc.Objects), []);
            var size = doc.Objects.Size;
            PdfStream? overlay = null;
            if (hasOverlay)
            {
                overlay = goodOverlay ? valid : invalid;
            }

            var placed = PdfFlattenAppearance.PlaceGenerated(session, new(good ? valid : invalid, overlay, bounds), out var reason);
            return good && (!hasOverlay || goodOverlay)
                ? placed is { Generated: true } && placed.Overlay.HasValue == hasOverlay && placed.Primary.Form.IsReference && session.AppearancesDrawn == 1
                : placed is null && reason == PdfFlattenSkipReason.UnusableAppearance && session.AppearancesDrawn == 0 && size == doc.Objects.Size;
        });

    /// <summary>A button without an appearance uses its explicit state first and then its field value.</summary>
    [Test]
    public void StateAndValueChooseTheButtonDrawing() =>
        Gen.Select(Gen.OneOf(string.Empty, Off, On), Gen.OneOf(string.Empty, Off, On)).Sample(static (state, value) =>
        {
            var selected = state.Length == 0 ? value : state;
            var actual = Draw(state, value);
            var reference = Draw(selected == On ? On : Off, string.Empty);
            return actual.AsSpan().SequenceEqual(reference);

            static byte[] Draw(string state, string value)
            {
                var appearance = state.Length == 0 ? string.Empty : $"/AS {state}";
                var field = value.Length == 0 ? string.Empty : $"/V {value}";
                using var doc = StructureDocuments.OpenPage(
                    "/AcroForm << /Fields [4 0 R] >>",
                    "/Annots [4 0 R]",
                    $"<< /Subtype /Widget /FT /Btn /Rect [0 0 16 16] /T (check) {appearance} {field} >>");
                using var edit = PdfDocumentEditing.BeginEdit(doc, "Generate button");
                using var budget = FuzzInputs.Budget();
                var session = new PdfFlattenSession(doc, edit, PdfFlattenOptions.Default, budget.Token);
                var page = PdfDocumentPages.GetPage(doc, 0);
                var result = PdfFlattenAppearance.Resolve(session, page, page.Dictionary.GetArray(KnownName.Annots)!, 0, out _)!;
                return StoreReading.GetObject(doc.Objects, result.Primary.Form.AsReference()).AsStream()!.DecodeToArray(budget.Token);
            }
        });

    /// <summary>A widget with missing resources and an ordinary annotation cannot use the same repaired stream.</summary>
    [Test]
    public void SharedAppearanceIsRepairedForItsConsumer() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (widgetFirst, withDefaults) =>
        {
            const string geometry = "/Rect [0 0 10 10] /AP << /N 6 0 R >>";
            var defaults = withDefaults ? "/DR << /Font << >> >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields [4 0 R] {defaults} >>",
                "/Annots [4 0 R 5 0 R]",
                $"<< /Subtype /Widget /FT /Tx /T (label) {geometry} >>",
                $"<< /Subtype /Square {geometry} >>",
                MiniPdf.Stream("/BBox [0 0 1 1]", "q Q"));
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Resolve shared appearances");
            using var budget = FuzzInputs.Budget();
            var session = new PdfFlattenSession(doc, edit, PdfFlattenOptions.Default, budget.Token);
            var page = PdfDocumentPages.GetPage(doc, 0);
            var notes = page.Dictionary.GetArray(KnownName.Annots)!;
            var first = widgetFirst ? 0 : 1;
            var one = PdfFlattenAppearance.Resolve(session, page, notes, first, out _)!.Primary.Form.AsReference();
            var two = PdfFlattenAppearance.Resolve(session, page, notes, 1 - first, out _)!.Primary.Form.AsReference();
            var again = PdfFlattenAppearance.Resolve(session, page, notes, first, out _)!.Primary.Form.AsReference();
            var widget = StoreReading.GetObject(doc.Objects, widgetFirst ? one : two).AsStream()!.Dictionary;
            var square = StoreReading.GetObject(doc.Objects, widgetFirst ? two : one).AsStream()!.Dictionary;
            return one == again && (one != two) == withDefaults && widget.ContainsKey(KnownName.Resources) == withDefaults
                && !square.ContainsKey(KnownName.Resources) && widget.IsName(KnownName.Subtype, KnownName.Form);
        });

    /// <summary>An empty rectangle or unusable box is different from a missing state in a usable normal appearance dictionary.</summary>
    [Test]
    public void UnusableGeometryAndMissingStatesAreDistinguished() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (empty, states) =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Annots [4 0 R]",
                $"<< /Subtype /Square /Rect {(empty ? "[0 0 0 1]" : "[0 0 10 10]")} /AP << /N {(states ? "<< >>" : "5 0 R")} >> >>",
                MiniPdf.Stream("/BBox [0 0 0 0]", string.Empty));
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Read appearance geometry");
            var session = new PdfFlattenSession(doc, edit, PdfFlattenOptions.Default, CancellationToken.None);
            var page = PdfDocumentPages.GetPage(doc, 0);
            var result = PdfFlattenAppearance.Resolve(session, page, page.Dictionary.GetArray(KnownName.Annots)!, 0, out var reason);
            return result is null && reason == (!empty && states ? PdfFlattenSkipReason.NoAppearance : PdfFlattenSkipReason.UnusableAppearance);
        });
}
