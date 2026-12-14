// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks camera projection when clipping and field-of-view settings are incomplete.</summary>
public sealed class U3dCamerasFuzzTests
{
    /// <summary>The projection flag for an orthographic view.</summary>
    private const uint Orthographic = 2;

    /// <summary>A half turn measured in degrees.</summary>
    private const float HalfTurn = 180;

    /// <summary>Missing or unusable settings select the same projection as an unspecified view.</summary>
    [Test]
    public void InvalidSettingsUseDefaultPerspective() =>
        Gen.Select(Gen.Byte, Gen.OneOf(float.NaN, 0, -1, float.Epsilon, HalfTurn, float.PositiveInfinity)).Sample(static (width, angle) =>
        {
            var aspect = 1F + width;
            var defaults = Project(null, aspect);
            var settings = new U3dViewSettings(0, -1, 0, angle, 0, 0, 0);
            return Project(settings, aspect) == defaults && Project(settings with { Attributes = Orthographic }, aspect) == defaults;
        });

    /// <summary>Valid clip distances, aspect ratio and projection sizes produce the specified matrices.</summary>
    [Test]
    public void ValidProjectionMatchesView() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (depth, extent) =>
        {
            var near = depth + 1F;
            var far = near + extent + 1;
            var height = extent + 1F;
            var settings = new U3dViewSettings(Orthographic, near, far, U3dTestScenes.FieldOfView, height, 0, 0);
            const float radians = U3dTestScenes.FieldOfView * MathF.PI / HalfTurn;
            return Project(settings, height) == Matrix4x4.CreateOrthographic(height * height, height, near, far)
                && Project(settings with { Attributes = 0 }, height) == Matrix4x4.CreatePerspectiveFieldOfView(radians, height, near, far);
        });

    /// <summary>Creates the projection of a single view node.</summary>
    /// <param name="settings">The settings stored on the node.</param>
    /// <param name="aspect">The width divided by the height.</param>
    /// <returns>The camera's projection matrix.</returns>
    private static Matrix4x4 Project(U3dViewSettings? settings, float aspect)
    {
        U3dSceneNode[] nodes = [new(U3dNodeKind.View, U3dTestScenes.CameraNode, [], [], string.Empty, 0, settings)];
        var model = new U3dModel(new U3dSceneBuilder().Build(), nodes, [], [], [], [], [], [], [], [], []);
        return U3dCameras.Create(new(model), new(nodes, 1), null, aspect).Projection;
    }
}
