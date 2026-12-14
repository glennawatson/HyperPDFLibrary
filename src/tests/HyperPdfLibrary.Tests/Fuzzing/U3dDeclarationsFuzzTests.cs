// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which parts of a declaration must be present before its name and counts can be published.</summary>
public sealed class U3dDeclarationsFuzzTests
{
    /// <summary>The number of sampled primitive counts and node names.</summary>
    private const int Samples = 16;

    /// <summary>Prefixes cannot publish partial names or counts. Oversized shapes still report their declared size.</summary>
    [Test]
    public void PublishesOnlyCompleteDeclarations() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (value, large) =>
            {
                var name = new string('n', value + 1);
                var count = (large ? U3dDeclarations.MaxPrimitives + 1 : 0) + value;
                var valid = new U3dSceneBuilder();
                var shape = U3dBuilder.ShapeData(name, count, value, value);
                U3dDeclarations.Apply((uint)U3dBlockType.PointSetDeclaration, shape, valid);
                var scene = valid.Build();
                var damaged = new U3dSceneBuilder();
                U3dDeclarations.Apply((uint)U3dBlockType.PointSetDeclaration, shape.AsSpan(..^1), damaged);
                U3dDeclarations.Apply((uint)U3dBlockType.MaterialResource, U3dBuilder.Text(name).AsSpan(..^1), damaged);
                U3dDeclarations.Apply((uint)U3dBlockType.ViewNode, [], damaged);
                U3dDeclarations.Apply((uint)U3dBlockType.ModelNode, U3dBuilder.Join(U3dBuilder.Text(name), U3dBuilder.Words(1)), damaged);
                U3dDeclarations.Apply((uint)U3dBlockType.LightNode, U3dBuilder.NodeData(name, [], []), damaged);
                var rejected = damaged.Build();
                return scene.Geometry.Single().Name == name && scene.IsComplete == !large && !rejected.IsComplete
                    && rejected.Geometry.Length == 0 && rejected.Resources.Length == 0 && rejected.Nodes.Length == 0;
            },
            iter: Samples);
}
