// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks exact intent names, black-point mode spellings and the resulting rendering slots.</summary>
public sealed class ColorRenderingNamesFuzzTests
{
    /// <summary>Known names round trip; a suffix makes the whole name unknown.</summary>
    [Test]
    public void RenderingNamesAreExact() => Gen.Byte.Sample(static suffix =>
    {
        foreach (var intent in Enum.GetValues<IccIntent>())
        {
            var name = Encoding.ASCII.GetBytes(intent.ToString());
            if (ColorRenderingNames.ReadIntent(name) != intent || ColorRenderingNames.ReadIntent([.. name, suffix]) != IccIntent.RelativeColorimetric)
            {
                return false;
            }

            foreach (var mode in Enum.GetValues<BlackPointCompensationMode>())
            {
                var spelling = mode == BlackPointCompensationMode.Default ? "Default" : mode.ToString().ToUpperInvariant();
                var bytes = Encoding.ASCII.GetBytes(spelling);
                var rendering = IccRendering.From(intent, mode);
                var compensate = intent != IccIntent.AbsoluteColorimetric && mode != BlackPointCompensationMode.Off;
                if (!ColorRenderingNames.TryReadBlackPointMode(bytes, out var parsed) || parsed != mode
                    || ColorRenderingNames.TryReadBlackPointMode([.. bytes, suffix], out parsed) || parsed != BlackPointCompensationMode.Default
                    || rendering.Intent != intent || rendering.Compensate != compensate || rendering.Slot != ((int)intent * sizeof(ushort)) + (compensate ? 1 : 0))
                {
                    return false;
                }
            }
        }

        return IccRendering.Default == new IccRendering(IccIntent.RelativeColorimetric, true);
    });
}
