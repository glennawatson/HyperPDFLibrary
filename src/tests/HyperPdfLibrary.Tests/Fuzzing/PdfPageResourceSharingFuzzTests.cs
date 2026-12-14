// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that inline copies share exactly the resources named by the copied content.</summary>
public sealed class PdfPageResourceSharingFuzzTests
{
    /// <summary>The number of generated resource dictionaries.</summary>
    private const int Samples = 24;

    /// <summary>Reusing the same pending resource is allowed. Conflicting entries abort without a partial update.</summary>
    [Test]
    public void SharingIsIdempotentAndConflictsAreAtomic() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (pending, value) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
                var original = PdfPageContentReader.Read(doc, 0);
                var store = doc.Objects;
                var image = original.Objects.OfType<PdfImageObject>().Single(static i => !i.IsInline);
                var target = new PdfPageContent(doc, original.Page, null, null, Matrix3x2.Identity, [], 0);
                var change = Matrix3x2.CreateTranslation(value, 1);
                if (!PdfPageContentObjectCopy.TryCopyInline(original, target, image, change))
                {
                    return false;
                }

                var names = target.Pending.Select(static p => p.Name).ToArray();
                if (!names.Contains(image.Name) || !PdfPageContentObjectCopy.TryCopyInline(original, target, image, change) || names.Length != target.Pending.Count)
                {
                    return false;
                }

                target.Pending.Clear();
                var table = new PdfDictionary(store);
                table.Set(image.Name, PdfValue.FromInteger(value));
                var resources = new PdfDictionary(store);
                resources.Set(KnownName.XObject, PdfValue.FromDictionary(table));
                var other = new PdfPageContent(doc, original.Page, null, pending ? null : resources, Matrix3x2.Identity, [], 0);
                if (pending)
                {
                    PdfPageContentEditing.AddResource(other, KnownName.XObject, image.Name, PdfValue.FromInteger(value));
                }

                var count = other.Pending.Count;
                using var foreign = PdfDocumentReader.Open(PageObjectSamples.Mixed(), null);
                return !PdfPageResourceSharing.TryShare(original, other, " /Im10 Do /F1 12 Tf /Im#31 Do"u8) && other.Pending.Count == count
                    && !PdfPageContentObjectCopy.TryCopyInline(original, PdfPageContentReader.Read(foreign, 0), image, change);
            },
            iter: Samples);

    /// <summary>Only resource operands are copied. Names in comments, strings and inline pixel bytes are not operands.</summary>
    [Test]
    public void OperatorsSelectTheirOwnCategory() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (indexed, value) =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty), null);
            var source = PdfPageContentReader.Read(doc, 0);
            var target = new PdfPageContent(doc, source.Page, null, null, Matrix3x2.Identity, [], 0);
            var selected = doc.Objects.Names.Intern("Res"u8);
            var unused = doc.Objects.Names.Intern("Other"u8);
            KnownName[] categories = [KnownName.Font, KnownName.XObject, KnownName.ExtGState, KnownName.Pattern, KnownName.ColorSpace, KnownName.Properties, KnownName.Shading];
            foreach (var category in categories)
            {
                PdfPageContentEditing.AddResource(source, category, selected, PdfValue.FromInteger(value));
                PdfPageContentEditing.AddResource(source, category, unused, PdfValue.FromInteger(1));
            }

            var commands = "% /Other Do\n BT /Res 1 Tf (/Other) Tj ET /Res Do /Res gs /Res CS /Res cs /Res SCN /Res scn /Res sh /P /Res BDC EMC /P /Res DP"u8;
            if (!PdfPageResourceSharing.TryShare(source, target, commands) || target.Pending.Count != categories.Length || target.Pending.Exists(p => p.Name != selected))
            {
                return false;
            }

            target.Pending.Clear();
            var inline = indexed ? "BI /W 1 /H 1 /CS [/I /Res 0 (a)] ID /Other EI"u8 : "BI /W 1 /H 1 /CS /Res ID /Other EI"u8;
            if (!PdfPageResourceSharing.TryShare(source, target, inline) || target.Pending.Single().Category != KnownName.ColorSpace)
            {
                return false;
            }

            target.Generated.Add(new(KnownName.ColorSpace, selected, PdfValue.FromInteger(-1), null));
            return !PdfPageResourceSharing.TryShare(source, target, inline) && target.Pending.Count == 1;
        });

    /// <summary>Copying a styled path makes its generated opacity resource available to the copy as well as the original.</summary>
    [Test]
    public void CopiesOfEditedPathsKeepTheirOpacity() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (asForm, alpha) =>
            {
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page("0 0 1 1 re f"), null);
                var page = PdfPageContentReader.Read(doc, 0);
                var original = page.Objects.Single();
                var opacity = (float)alpha / byte.MaxValue;
                original.SetOpacity(opacity);
                if (asForm)
                {
                    PdfPageContentObjectCopy.DrawOnTop(page, original, Matrix3x2.Identity);
                }
                else if (!PdfPageContentObjectCopy.TryCopyInline(page, page, original, Matrix3x2.Identity))
                {
                    return false;
                }

                original.SetOpacity(1 - opacity);
                PdfPageContentApplication.Apply(page);
                var saved = PdfPageContentReader.Read(doc, 0);
                var second = saved.Objects[^1];
                var copy = second is PdfFormObject form ? form.GetContent().Objects.Single() : second;
                const float tolerance = 0.00001F;
                return Math.Abs(copy.OriginalFillAlpha - opacity) < tolerance && Math.Abs(saved.Objects[0].OriginalFillAlpha - (1 - opacity)) < tolerance;
            },
            iter: Samples);
}
