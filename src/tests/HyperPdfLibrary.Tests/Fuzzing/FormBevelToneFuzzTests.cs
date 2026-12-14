// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the direction and magnitude of the lighting used on raised and recessed borders.</summary>
public sealed class FormBevelToneFuzzTests
{
    /// <summary>Four steps per component keep expected shade values exactly representable.</summary>
    private const int Steps = 4;

    /// <summary>Every device space moves halfway towards white or black, with ink moving in the opposite direction to light.</summary>
    [Test]
    public void BorderTonesUseTheCorrectDeviceSpace() =>
        Gen.Select(Gen.Int[0, Steps], Gen.Bool, Gen.Bool).Sample(static (step, lit, stroke) =>
        {
            var value = (float)step / Steps;
            const int invalid = 2;
            const int tooMany = 5;
            const int rgb = 3;
            const int cmyk = 4;
            const float defaultGray = 0.75F;
            foreach (var count in new[] { 0, 1, invalid, rgb, cmyk, tooMany })
            {
                var components = Enumerable.Repeat(value, count).ToArray();
                var color = count == 0 ? null : PdfArray.FromNumbers(null, components);
                var builder = default(PdfContentBuilder);
                try
                {
                    var supported = count is not (invalid or tooMany);
                    if (FormBevelTone.TryWrite(ref builder, color, lit, stroke) != supported)
                    {
                        return false;
                    }

                    var shaded = ((count == 0 ? defaultGray : value) + (lit != (count == cmyk) ? 1 : 0)) * FormBevelTone.Shift;
                    var op = count switch { rgb => "rg", cmyk => "k", _ => "g" };
                    var expected = $"{string.Join(' ', Enumerable.Repeat(shaded.ToString(CultureInfo.InvariantCulture), Math.Max(count, 1)))} {(stroke ? op.ToUpperInvariant() : op)}";
                    if (Encoding.ASCII.GetString(builder.WrittenSpan).Trim() != (supported ? expected : string.Empty))
                    {
                        return false;
                    }
                }
                finally
                {
                    builder.Dispose();
                }
            }

            return true;
        });
}
