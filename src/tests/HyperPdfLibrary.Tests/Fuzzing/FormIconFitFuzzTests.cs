// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks push button icon placement against the dimensions and alignment recorded in the field.</summary>
public sealed class FormIconFitFuzzTests
{
    /// <summary>Alignment used when a component is absent.</summary>
    private const float Center = 0.5F;

    /// <summary>The largest generated side of an icon or space.</summary>
    private const int MaximumSide = 12;

    /// <summary>The scale policy and the aspect ratio determine the two extents; alignment positions the remaining space.</summary>
    [Test]
    public void PlacedIconUsesTheConfiguredScaleAndAlignment() =>
        Gen.Select(Gen.Int[0, MaximumSide], Gen.Int[0, MaximumSide], Gen.Int[0, MaximumSide], Gen.Int[0, MaximumSide], Gen.Bool).Sample(static (width, height, availableX, availableY, proportional) =>
        {
            foreach (var policy in Enum.GetValues<FormIconScale>())
            {
                var fit = new FormIconFit(policy, proportional, 1, Center, false);
                var placed = fit.Place(width, height, availableX, availableY);
                if (width == 0 || height == 0 || availableX == 0 || availableY == 0)
                {
                    if (placed != new FormIconPlacement(1, 1, 0, 0))
                    {
                        return false;
                    }

                    continue;
                }

                var scale = policy == FormIconScale.Always || (policy == FormIconScale.WhenTooBig && (width > availableX || height > availableY))
                    || (policy == FormIconScale.WhenTooSmall && width < availableX && height < availableY);
                var x = scale ? (float)availableX / width : 1;
                var y = scale ? (float)availableY / height : 1;
                if (proportional)
                {
                    x = Math.Min(x, y);
                    y = x;
                }

                if (placed != new FormIconPlacement(x, y, availableX - (width * x), (availableY - (height * y)) * Center))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Each named policy and optional fit key is read independently; alignment clamps only supplied values.</summary>
    [Test]
    public void FitDictionarySuppliesOnlySpecifiedKeys() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Int[-MaximumSide, MaximumSide]).Sample(static (present, stretch, aligned, offset) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = doc.Objects;
            var properties = new PdfDictionary(store);
            var fit = new PdfDictionary(store);
            if (FormIconFit.Read(null, store.Names) != FormIconFit.Default || FormIconFit.Read(properties, store.Names) != FormIconFit.Default)
            {
                return false;
            }

            properties.Set(store.Names.Intern("IF"u8), PdfValue.FromDictionary(fit));
            fit.Set(KnownName.S, PdfValue.FromName(stretch ? KnownName.A : KnownName.P));
            fit.Set(store.Names.Intern("FB"u8), PdfValue.FromBoolean(present));
            if (aligned)
            {
                fit.Set(KnownName.A, PdfValue.FromArray(present ? PdfArray.FromNumbers(store, [offset, 1]) : PdfArray.FromNumbers(store, [offset])));
            }

            foreach (var policy in Enum.GetValues<FormIconScale>())
            {
                var name = policy switch
                {
                    FormIconScale.WhenTooBig => KnownName.B,
                    FormIconScale.WhenTooSmall => KnownName.S,
                    FormIconScale.Never => KnownName.N,
                    _ => KnownName.A,
                };
                fit.Set(store.Names.Intern("SW"u8), PdfValue.FromName(name));
                var expected = new FormIconFit(policy, !stretch, aligned ? Math.Clamp(offset, 0, 1) : Center, aligned && present ? 1 : Center, present);
                if (FormIconFit.Read(properties, store.Names) != expected)
                {
                    return false;
                }
            }

            return true;
        });
}
