// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independent colour transfer tables, including premultiplied and stencil pixels.</summary>
public sealed class PdfTransferFuzzTests
{
    /// <summary>Each channel uses its own table; gray uses green and masks retain their coverage.</summary>
    [Test]
    public void TablesMapEachChannel() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (r, g, b, opacity) =>
    {
        var tables = new byte[PdfTransfer.Entries * PdfTransfer.Channels];
        for (var i = 0; i < tables.Length; i++)
        {
            tables[i] = (byte)i;
        }

        if (new PdfTransfer(tables) is not { IsIdentity: true, IsUniform: true })
        {
            return false;
        }

        for (var i = 0; i < PdfTransfer.Entries; i++)
        {
            tables[i] = (byte)(byte.MaxValue - i);
        }

        var transfer = new PdfTransfer(tables);
        if (transfer.IsIdentity || transfer.IsUniform || transfer.Red[r] != byte.MaxValue - r || transfer.Green[g] != g || transfer.Blue[b] != b)
        {
            return false;
        }

        tables.AsSpan(0, PdfTransfer.Entries).CopyTo(tables.AsSpan(PdfTransfer.Entries));
        transfer = new(tables);
        if (transfer.IsUniform || transfer.Apply((uint)((r << 0x10) | (g << 0x08) | b)) != (((byte.MaxValue - r) << 0x10) | ((byte.MaxValue - g) << 0x08) | b))
        {
            return false;
        }

        var gray = new PdfImageData(1, 1, [g], false, false, PdfImageCodec.None) { IsGray = true };
        transfer.ApplyTo(gray);
        var mask = new PdfImageData(1, 1, [r], true, true, PdfImageCodec.None);
        transfer.ApplyTo(mask);
        var unsupported = new PdfImageData(1, 1, [b], false, false, PdfImageCodec.Unknown);
        transfer.ApplyTo(unsupported);
        foreach (var alpha in new[] { (byte)0, opacity, byte.MaxValue })
        {
            var premul = Math.Min(r, alpha);
            var image = new PdfImageData(1, 1, [premul, premul, premul, alpha], false, false, PdfImageCodec.None);
            transfer.ApplyTo(image);
            if (image.Pixels[0] != premul || image.Pixels[1] != alpha - premul || image.Pixels[0x02] != alpha - premul || image.Pixels[^1] != alpha)
            {
                return false;
            }
        }

        return gray.Pixels[0] == byte.MaxValue - g && mask.Pixels[0] == r && unsupported.Pixels[0] == b;
    });
}
