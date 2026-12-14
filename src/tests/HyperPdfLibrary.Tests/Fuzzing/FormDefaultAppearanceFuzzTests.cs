// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks missing operands and complete colour instructions in a field's default appearance.</summary>
public sealed class FormDefaultAppearanceFuzzTests
{
    /// <summary>Both slash-prefixed font operands and bare names from imperfect default appearances resolve the same escapes.</summary>
    [Test]
    public void FontOperandsKeepTheDecodedName() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (slash, suffix) =>
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"Test{suffix}");
            return DefaultAppearance.ReadFontName($"{(slash ? "/" : string.Empty)}{name}#20Font 1 Tf") == $"{name} Font";
        });

    /// <summary>An incomplete colour defaults to black. A complete colour keeps the supplied components.</summary>
    [Test]
    public void ColorOperatorsRequireAllTheirComponents() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (first, second) =>
        {
            var red = first ? 1 : 0;
            var green = second ? 1 : 0;
            var complete = DefaultAppearance.Parse(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{red} {green} 1 rg")));
            return DefaultAppearance.Parse("rg"u8).Color == default
                && DefaultAppearance.Parse("1 0 k"u8).Color == default
                && complete.Color == new DaColor(DaColorKind.Rgb, red, green, 1, 0);
        });
}
