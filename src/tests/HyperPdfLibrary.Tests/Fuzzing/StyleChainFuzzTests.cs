// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Resolves styles based on each other in any pattern, including circles and styles that do not exist.</summary>
public sealed class StyleChainFuzzTests
{
    /// <summary>The number of style names; the last is never added.</summary>
    private const int Names = 5;

    /// <summary>The number of style sheets.</summary>
    private const int Samples = 500;

    /// <summary>A style resolves to a typeface, or is refused.</summary>
    [Test]
    public void AStyleResolvesOrIsRefused() =>
        Gen.Select(Gen.Int[0, Names - 1].Array[Names - 1], Gen.Bool.Array[Names - 1], Gen.Int[0, Names - 1]).Sample(
            static (bases, typefaces, wanted) =>
            {
                var family = PdfFontFamily.FromBundled(CompositionKit.CreateCreator(false), PdfBundledFontFamily.Sans);
                var sheet = new PdfStyleSheet();
                for (var i = 0; i < bases.Length; i++)
                {
                    // A style based on itself has no base here; a circle goes through others.
                    sheet.Add(new(Name(i)) { BasedOn = bases[i] == i ? null : Name(bases[i]), Character = typefaces[i] ? new() { Family = family } : null });
                }

                try
                {
                    return ReferenceEquals(sheet.Resolve(Name(wanted)).Character.GetFamily(), family);
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Names a style.</summary>
    /// <param name="index">The style's number.</param>
    /// <returns>The name.</returns>
    private static string Name(int index) => $"S{index}";
}
