// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independent ambient, directional and distance-attenuated light contributions.</summary>
public sealed class U3dLightRigFuzzTests
{
    /// <summary>The number of generated lights.</summary>
    private const int Samples = 32;

    /// <summary>Error allowed in the light intensity after division.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>Ambient lights do not depend on position; a directional light uses its axis, and a point light uses its distance.</summary>
    [Test]
    public void EachKindUsesItsOwnCoordinates() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (level, singular) =>
            {
                using var budget = FuzzInputs.Budget();
                var source = U3dModelReader.Read(U3dTestScenes.RedQuad(false), U3dLimits.Default, budget.Token);
                var intensity = level + 1;
                var distance = level + 1;
                foreach (var kind in Enum.GetValues<U3dLightKind>())
                {
                    var transform = Matrix4x4.CreateScale(1, singular ? 0 : intensity, 1) * Matrix4x4.CreateTranslation(0, -distance, 0);
                    U3dSceneNode node = new(U3dNodeKind.Light, "lamp", [string.Empty], [transform], "lamp resource", 0, null);
                    U3dLight light = new("lamp resource", 1, kind, Vector3.One, Vector3.UnitY, 0, intensity);
                    var scene = new U3dRenderScene(source with { Nodes = [node], Lights = [light] });
                    var rig = U3dLightRig.Collect(scene, new([node], 1), Vector3.UnitY);
                    var direct = kind switch
                    {
                        U3dLightKind.Ambient => 0,
                        U3dLightKind.Directional => singular ? 0 : intensity,
                        _ => (float)intensity / distance,
                    };
                    if (rig.Ambient != new Vector3(kind == U3dLightKind.Ambient ? intensity : 0)
                        || !(Vector3.Distance(rig.Direct(Vector3.Zero, -Vector3.UnitY), new(direct)) < Tolerance))
                    {
                        return false;
                    }

                    if (kind is U3dLightKind.Point or U3dLightKind.Spot && rig.Direct(transform.Translation, Vector3.UnitY) != Vector3.Zero)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);
}
