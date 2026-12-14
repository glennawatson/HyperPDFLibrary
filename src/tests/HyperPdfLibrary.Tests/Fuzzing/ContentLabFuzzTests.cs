// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Interprets random sequences of lab snippets after a random graphics state setting and under random viewer settings, and
/// checks that every saved state, group, mark and clip scope is closed again.
/// </summary>
public sealed class ContentLabFuzzTests
{
    /// <summary>The most snippets in one content stream.</summary>
    private const int MostSnippets = 60;

    /// <summary>The number of content streams tried on each device.</summary>
    private const int Samples = 800;

    /// <summary>The number of devices a stream runs on.</summary>
    private const int Documents = 3;

    /// <summary>The number of failing calls tried.</summary>
    private const int Failures = 600;

    /// <summary>A snippet of the lab, or a graphics state setting written part way.</summary>
    private static readonly Gen<string> Snippets = Gen.OneOf(
        Gen.Int[0, ContentLabSnippets.All.Length - 1].Select(static index => ContentLabSnippets.All[index]),
        Gen.Int[0, ContentLabSnippets.All.Length - 1].Select(static index => ContentLabSnippets.All[index]),
        Gen.Int[0, ContentLabSnippets.Prefixes.Length - 1].Select(static index => ContentLabSnippets.Prefixes[index]));

    /// <summary>A content stream.</summary>
    private static readonly Gen<string> Contents = Snippets.Array[1, MostSnippets].Select(static snippets => string.Join('\n', snippets));

    /// <summary>A colorant that may be hidden.</summary>
    private static readonly Gen<string> Colorants = Gen.OneOf(
        Gen.OneOf(Gen.Const("Spot"), Gen.Const("Black"), Gen.Const("Cyan"), Gen.Const("Magenta")),
        Gen.OneOf(Gen.Const("Yellow"), Gen.Const("All"), Gen.Const("E")));

    /// <summary>A colorant to proof, or none.</summary>
    private static readonly Gen<string?> Proofs = Gen.OneOf(Gen.Const((string?)null), Gen.Const((string?)"Cyan"), Gen.Const((string?)"Spot"));

    /// <summary>Viewer settings.</summary>
    private static readonly Gen<ContentLabOptions> Settings = Gen.Select(
        Gen.Select(Colorants.Array[0, 3], Proofs, Gen.Bool, Gen.Bool),
        Gen.Select(Gen.Bool, Gen.Int[-1, 1], Gen.OneOf(Gen.Const(float.PositiveInfinity), Gen.Single[0.1F, 2F]), Gen.Bool),
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool),
        Gen.Select(Gen.Int[0, PdfLimits.MaxDrawDepth], Gen.Bool, Gen.Bool),
        static (colour, view, device, depth) => new ContentLabOptions("generated")
        {
            Hidden = colour.Item1,
            Proof = colour.Item2,
            SimulateOverprint = colour.Item3,
            AreaReduction = colour.Item4,
            Printing = view.Item1,
            ZoomClass = view.Item2,
            ImageScale = view.Item3,
            Collect = view.Item4,
            CollectorDevice = device.Item1,
            Text = device.Item2,
            ReadsPixels = device.Item3,
            RetainsPaths = device.Item4,
            Depth = depth.Item2 ? depth.Item1 : 0,
            OutputIntent = depth.Item3,
        });

    /// <summary>Any content under any settings leaves the device balanced, with each way of decoding images.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void AnyContentUnderAnySettingLeavesNothingOpen(CancellationToken cancellationToken)
    {
        using var skia = ContentLab.OpenSkia();
        using var managed = ContentLab.OpenManaged();
        using var bare = ContentLab.OpenBare();
        FuzzShapes.Cycle(static shape => Gen.Select(Contents, Settings, Gen.Const(shape.Range(0, Documents - 1)))).Sample(
            (content, options, decoding) =>
            {
                var document = decoding switch
                {
                    0 => skia,
                    1 => managed,
                    _ => bare,
                };
                _ = ContentLab.Run(ContentLab.CreateCache(document, options), content, options, skia.DrawingServices.Backend, cancellationToken);
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>A damaged object that fails a device call costs only that operator.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void AFailingDeviceCallLeavesTheDeviceBalanced(CancellationToken cancellationToken)
    {
        using var document = ContentLab.OpenSkia();
        var calls = Gen.OneOf(
            Gen.OneOf(Gen.Const("Fill"), Gen.Const("Stroke"), Gen.Const("Clip"), Gen.Const("DrawImage")),
            Gen.OneOf(Gen.Const("DrawGlyph"), Gen.Const("PaintShading"), Gen.Const("BeginGroup")));
        Gen.Select(Contents, Settings, calls).Sample(
            (content, options, fail) =>
            {
                var failing = options with { FailOn = fail, CollectorDevice = false };
                _ = ContentLab.Run(ContentLab.CreateCache(document, failing), content, failing, document.DrawingServices.Backend, cancellationToken);
            },
            iter: Failures,
            threads: 1);
    }
}
