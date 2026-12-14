// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks explicit destinations, named destinations and actions pointing to another document.</summary>
public sealed class PdfDocumentNavigationFuzzTests
{
    /// <summary>Half a page number is never a valid index.</summary>
    private const double Fraction = 0.5;

    /// <summary>Each navigation action kind, with a target in which <c>#</c> stands for a generated number.</summary>
    private static readonly NavigationKind[] Kinds =
    [
        new("GoTo", "/D [3 0 R /XYZ # 0 1]", typeof(GoToAction), true),
        new("URI", "/URI (https://example.test/#)", typeof(UriAction), false),
        new("GoToR", "/F (map#.pdf)", typeof(RemoteGoToAction), true),
        new("Launch", "/F (tool#.exe)", typeof(LaunchAction), true),
        new("GoToE", "/D (name#)", typeof(EmbeddedGoToAction), false),
        new("Named", "/N /Page#", typeof(NamedAction), false),
        new("JavaScript", "/JS (run(#))", typeof(JavaScriptAction), true),
    ];

    /// <summary>Every navigation action reads its own target; a kind that cannot work without one is left unsupported.</summary>
    [Test]
    public void NavigationActionKindsReadTheirOwnTargets() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(Kinds)), Gen.Const(shape.Flag()), Gen.Byte)).Sample(static (kind, present, number) =>
        {
            const int actionNumber = 4;
            var text = number.ToString(CultureInfo.InvariantCulture);
            var target = present ? kind.Target.Replace("#", text, StringComparison.Ordinal) : string.Empty;
            using var doc = StructureDocuments.Open(string.Empty, $"<< /S /{kind.Name} {target} >>");
            var result = PdfDocumentNavigation.ReadAction(doc, StructureDocuments.Dictionary(doc, actionNumber)).Value;
            if (!present)
            {
                return result?.GetType() == (kind.NeedsTarget ? typeof(UnsupportedAction) : kind.Read);
            }

            return result?.GetType() == kind.Read && result.ToString()!.Contains(text, StringComparison.Ordinal);
        });

    /// <summary>Fit modes choose specific array slots. Fractional, negative and oversized page numbers cannot select another page by accident.</summary>
    [Test]
    public void ExplicitPageNumbersAndCoordinatesAreNotCoerced() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (coordinate, wrapped) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var store = document.Objects;
            var p = PdfValue.FromInteger(0);
            var x = PdfValue.FromInteger(coordinate);
            var top = PdfValue.FromInteger(coordinate + 1);
            var zoom = PdfValue.FromReal(Fraction);
            return Check(KnownName.XYZ, coordinate, coordinate + 1, (float)Fraction) && Check(KnownName.FitH, null, coordinate, null)
                && Check(KnownName.FitBH, null, coordinate, null) && Check(KnownName.FitV, coordinate, null, null) && Check(KnownName.FitBV, coordinate, null, null)
                && Check(KnownName.FitR, coordinate, 1, null) && Check(KnownName.Fit, null, null, null)
                && Invalid(PdfValue.FromReal(Fraction)) && Invalid(PdfValue.FromInteger((long)int.MaxValue + 1)) && Invalid(PdfValue.FromInteger(-1)) && Invalid(default);

            bool Check(KnownName fit, float? left, float? y, float? scale)
            {
                var array = new PdfArray(store, [p, PdfValue.FromName(fit), x, top, zoom, PdfValue.FromInteger(1)]);
                var value = PdfValue.FromArray(array);
                if (wrapped)
                {
                    var dictionary = new PdfDictionary(store);
                    dictionary.Set(KnownName.D, value);
                    value = PdfValue.FromDictionary(dictionary);
                }

                var expected = new PdfDestination(0, left, y, scale);
                return PdfDocumentNavigation.ReadOtherDocumentDestination(array) == expected && PdfDocumentNavigation.ResolveDestination(document, value) == expected;
            }

            bool Invalid(PdfValue page)
            {
                var array = new PdfArray(store, [page, PdfValue.FromName(KnownName.Fit)]);
                return PdfDocumentNavigation.ReadOtherDocumentDestination(array) is null && PdfDocumentNavigation.ResolveDestination(document, PdfValue.FromArray(array)) is null;
            }
        });

    /// <summary>Remote actions preserve named targets, read URL file specifications and leave unknown numeric pages at the default.</summary>
    [Test]
    public void RemoteFileReferencesRetainNamesAndRejectInvalidPageNumbers() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (name, url) =>
        {
            const int actionNumber = 4;
            var spec = url ? "<< /FS /URL /F (https://example.test/map.pdf) >>" : "(map.pdf)";
            using var doc = StructureDocuments.Open(
                "/Dests << /mark << /D [3 0 R /Fit] >> >>",
                $"<< /S /GoToR /F {spec} /D {(name ? "/mark" : "(mark)")} >>");
            var action = StructureDocuments.Dictionary(doc, actionNumber).Clone();
            var result = PdfDocumentNavigation.ReadAction(doc, action).Value;
            var local = PdfDocumentNavigation.ResolveDestination(doc, action.Get(KnownName.D));
            if (local is not { PageIndex: 0 } || (url ? result is not UriAction : result is not RemoteGoToAction { NamedDestination: "mark" }))
            {
                return false;
            }

            action.Set(KnownName.F, PdfValue.FromString("map.pdf"u8.ToArray()));
            action.Set(KnownName.D, PdfValue.FromArray(new(doc.Objects, [PdfValue.FromReal(actionNumber + Fraction)])));
            var invalid = PdfDocumentNavigation.ReadAction(doc, action).Value;
            _ = action.Remove(KnownName.D);
            var absent = PdfDocumentNavigation.ReadAction(doc, action).Value;
            _ = action.Remove(KnownName.F);
            return invalid is RemoteGoToAction { PageIndex: 0 } && absent is RemoteGoToAction { PageIndex: 0 } && PdfDocumentNavigation.ReadAction(doc, action).Value is UnsupportedAction;
        });

    /// <summary>A navigation action kind and what reading it gives.</summary>
    /// <param name="Name">The /S name.</param>
    /// <param name="Target">The target entries.</param>
    /// <param name="Read">The action type read with the target.</param>
    /// <param name="NeedsTarget">Whether the action is unsupported without its target.</param>
    private sealed record NavigationKind(string Name, string Target, Type Read, bool NeedsTarget);
}
