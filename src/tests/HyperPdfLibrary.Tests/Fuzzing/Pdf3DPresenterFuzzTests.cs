// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks still pictures, activation notes and view selection for embedded models.</summary>
public sealed class Pdf3DPresenterFuzzTests
{
    /// <summary>The smallest frame that shows the centre of the quad.</summary>
    private const int MinSide = 16;

    /// <summary>The largest frame drawn by a sample.</summary>
    private const int MaxSide = 40;

    /// <summary>The number of generated pictures.</summary>
    private const int Samples = 32;

    /// <summary>The requested view takes precedence over the default view index and selector.</summary>
    [Test]
    public void ChoosesViewAndKeepsModelInactive() =>
        Gen.Select(Gen.Bool, Gen.Int[MinSide, MaxSide], Gen.OneOf("PV", "PO", "XA")).Sample(
            static (compressed, side, condition) =>
            {
                using var budget = FuzzInputs.Budget();
                const string unknown = "Missing camera";
                var camera = new Pdf3DView(null, U3dTestScenes.CameraNode, null, [], 0, null, null, null, [], 0, 0);
                var stream = new Pdf3DStream("U3D", new(new(null), U3dTestScenes.RedQuad(compressed)), [camera], 0, unknown);
                var activation = new Pdf3DActivation(condition, "XD", "I", "U", false, false);
                var annotation = new Pdf3DAnnotation(stream, activation, null, null);
                foreach (var index in new int?[] { -1, null, 0, 1 })
                {
                    var input = annotation with { Stream = stream with { DefaultViewIndex = index } };
                    var picture = Pdf3DPresenter.Present(input, "  Model  ", side, side, budget.Token);
                    var expected = index == 0 ? U3dTestScenes.CameraNode : string.Empty;
                    if (picture.Frame is not { } frame || frame.ViewName != expected || frame.Width != side || frame.Height != side
                        || U3dFramePixels.Count(frame, U3dFramePixels.Red) == 0 || !picture.RequiresUserAction
                        || (picture.ActivationNote is null) != (condition == "XA") || !picture.FallbackText.StartsWith("Model ", StringComparison.Ordinal))
                    {
                        return false;
                    }
                }

                var overridden = annotation with { InitialView = camera with { InternalName = unknown } };
                return Pdf3DPresenter.Present(overridden, null, side, side, budget.Token).Frame?.ViewName.Length == 0;
            },
            iter: Samples);

    /// <summary>Without drawable geometry the presenter explains what it received and returns no frame.</summary>
    [Test]
    public void ExplainsMissingGeometry() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                using var budget = FuzzInputs.Budget();
                var stream = new Pdf3DStream("U3D", new(new(null), bytes), [], null, null);
                var options = new U3dRenderOptions(0, 1, null, Vector4.Zero);
                var limits = U3dLimits.Default;
                var malformed = Pdf3DPresenter.Present(new(stream, null, null, null), null, options, limits, budget.Token);
                foreach (var noModel in new[] { null, stream with { Subtype = "PRC" }, stream })
                {
                    var rejected = Pdf3DPresenter.Present(new(noModel, null, null, null), null, options, limits with { MaxBytes = -1 }, budget.Token);
                    if (rejected.Model is not null || rejected.Frame is not null || rejected.ActivationNote is not null || !rejected.RequiresUserAction)
                    {
                        return false;
                    }
                }

                return malformed.Model is not null && malformed.Frame is null && malformed.FallbackText.Contains("3D model", StringComparison.Ordinal);
            },
            iter: Samples);
}
