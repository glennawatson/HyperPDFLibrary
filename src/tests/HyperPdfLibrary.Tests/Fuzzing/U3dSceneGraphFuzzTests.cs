// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks world placement of shared nodes and the fallback after the instance budget runs out.</summary>
public sealed class U3dSceneGraphFuzzTests
{
    /// <summary>The budget for a shared parent and its child.</summary>
    private const int TwoInstances = 2;

    /// <summary>Each root transform is inherited by the child; without a remaining place the identity is used instead.</summary>
    [Test]
    public void ComposesTransformsFromRootToChild() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
        {
            var first = Matrix4x4.CreateTranslation(x, 0, 0);
            var second = Matrix4x4.CreateTranslation(0, y, 0);
            U3dSceneNode[] nodes =
            [
                new(U3dNodeKind.Group, "base", ["unknown"], [first], string.Empty, 0, null),
                new(U3dNodeKind.Group, "child", ["base"], [second], string.Empty, 0, null),
            ];
            var normal = new U3dSceneGraph(nodes, TwoInstances);
            var limited = new U3dSceneGraph(nodes, 1);
            return normal.PlacesOf(0).Single() == first && normal.PlacesOf(1).Single() == second * first
                && limited.PlacesOf(0).Single() == first && limited.PlacesOf(1).Single() == Matrix4x4.Identity;
        });
}
