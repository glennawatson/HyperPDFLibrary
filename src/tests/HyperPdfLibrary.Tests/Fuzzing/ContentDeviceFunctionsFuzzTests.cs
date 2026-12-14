// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks device functions independently of a particular output device.</summary>
public sealed class ContentDeviceFunctionsFuzzTests
{
    /// <summary>Gets an exponential interpolation that exchanges black and white.</summary>
    private static ReadOnlySpan<byte> Inverse => "<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [1] /C1 [0] >>"u8;

    /// <summary>A PDF number is true when nonzero, including either sign of a nonintegral fraction.</summary>
    [Test]
    public void BooleanOperandsDoNotTruncateFractions() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (magnitude, negative) =>
        {
            var value = PdfValue.FromReal((negative ? -magnitude : magnitude) / (double)byte.MaxValue);
            return ContentDeviceFunctions.TryReadBoolean(value, out var numeric) && numeric == (magnitude != 0)
                && ContentDeviceFunctions.TryReadBoolean(PdfValue.FromBoolean(negative), out var boolean) && boolean == negative
                && !ContentDeviceFunctions.TryReadBoolean(PdfValue.FromName(KnownName.Identity), out var ignored) && !ignored;
        });

    /// <summary>A transfer array treats a name as identity for one channel; a single function applies to all three.</summary>
    [Test]
    public void SampledTransferKeepsItsChannels() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (sample, split) =>
        {
            var parser = new PdfParser(Inverse.ToArray(), 0, null, new());
            var inverse = parser.ParseValue();
            var functions = new PdfArray(null, [inverse, PdfValue.FromName(KnownName.Identity), inverse]);
            var tables = ContentDeviceFunctions.BuildTransfer(split ? PdfValue.FromArray(functions) : inverse)!;
            var reversed = byte.MaxValue - sample;
            return tables.Red[sample] == reversed && tables.Blue[sample] == reversed && tables.Green[sample] == (split ? sample : reversed)
                && tables.IsUniform == !split && !tables.IsIdentity;
        });

    /// <summary>The second-version transfer, black generation and undercolour removal override the original entries in either insertion order.</summary>
    [Test]
    public void VersionTwoEntriesOverrideVersionOne() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (overrideDefault, reversed, useSecond) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            using var device = new DiscardingContentDevice();
            using var interpreter = new ContentInterpreter(PdfDocumentRendering.GetRenderCache(document), device, 0, cancellationToken: CancellationToken.None);
            var parser = new PdfParser(Inverse.ToArray(), 0, null, document.Objects.Names);
            var function = parser.ParseValue();
            var dictionary = new PdfDictionary(document.Objects);
            var name = PdfValue.FromName(KnownName.Identity);
            foreach (var first in reversed ? new[] { false, true } : [true, false])
            {
                if (!first && !useSecond)
                {
                    continue;
                }

                var value = first == overrideDefault ? function : name;
                dictionary.Set(first ? KnownName.BG : KnownName.BG2, value);
                dictionary.Set(first ? KnownName.UCR : KnownName.UCR2, value);
                dictionary.Set(first ? KnownName.TR : KnownName.TR2, value);
            }

            ContentExtendedGraphics.ApplyExtGState(interpreter, dictionary);
            var active = overrideDefault != useSecond;
            return (interpreter.State.BlackGeneration is not null) == active && (interpreter.State.UndercolorRemoval is not null) == active && (interpreter.State.Transfer is not null) == active;
        });
}
