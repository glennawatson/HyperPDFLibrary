// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the count and dimensions of texture layers and colours in shading descriptions.</summary>
public sealed class U3dShadingListFuzzTests
{
    /// <summary>The number of colour components and the largest supported texture dimension.</summary>
    private const int Components = 4;

    /// <summary>The specular flag of a shading description.</summary>
    private const int Specular = 2;

    /// <summary>A descriptor keeps all layer dimensions; no strict prefix of its bytes represents a complete descriptor.</summary>
    [Test]
    public void DecodesOnlyCompleteDescriptors() =>
        Gen.Select(Gen.UInt.Array[0, Components], Gen.Byte).Sample(static (layers, flags) =>
        {
            var data = new U3dValueWriter(true).U32(1).U32(flags).U32((uint)layers.Length);
            foreach (var layer in layers)
            {
                _ = data.U32(layer);
            }

            var bytes = data.U32(0).ToArray();
            for (var end = 0; end < bytes.Length; end++)
            {
                var incomplete = new U3dBitReader(bytes.AsSpan(0, end), null);
                if (U3dShadingList.ReadAll(ref incomplete) is not null)
                {
                    return false;
                }
            }

            var complete = new U3dBitReader(bytes, null);
            var lists = U3dShadingList.ReadAll(ref complete);
            var diffuse = (flags & 1) != 0;
            var specular = (flags & Specular) != 0;
            var colours = (diffuse ? Components : 0) + (specular ? Components : 0);
            return lists is [var shading] && shading.UsesDiffuse == diffuse && shading.UsesSpecular == specular
                && shading.LayerDimensions.AsSpan().SequenceEqual(layers)
                && U3dFreeFormDecoder.ExtraValues(shading) == colours + layers.Sum(static layer => (int)Math.Min(Components, layer));
        });
}
