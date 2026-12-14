// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that scene declarations are recovered in file order without guessing incomplete fields.</summary>
public sealed class U3dReaderFuzzTests
{
    /// <summary>The largest number of nodes in a generated scene.</summary>
    private const int MaxNodes = 20;

    /// <summary>A short header or chain stops that region, while an unrelated block does not hide later declarations.</summary>
    [Test]
    public void DamagedChainsKeepIndependentDeclarations() =>
        Gen.Byte.Sample(static extra =>
        {
            var header = U3dBuilder.Block((uint)U3dBlockType.FileHeader, [extra]);
            var file = new U3dBuilder()
                .Add(U3dBuilder.Block((uint)U3dBlockType.ModifierChain, [extra]))
                .Add(U3dBuilder.Chain("chain", 0, uint.MaxValue))
                .Add(U3dBuilder.Block(0, []))
                .Add(U3dBuilder.Block((uint)U3dBlockType.MotionResource, U3dBuilder.Text("motion")))
                .ToArray();
            var problems = U3dModelReader.Read(file).Problems;
            return !U3dReader.Read(header).IsComplete && Array.Exists(problems, static p => p.Contains("Animations", StringComparison.Ordinal))
                && Array.Exists(problems, static p => p.Contains("cut short", StringComparison.Ordinal));
        });

    /// <summary>Meshes without a base and meshes that need resolution updates describe their different limitations.</summary>
    [Test]
    public void MeshResolutionProblemsMatchDeclaredGeometry() =>
        Gen.Byte.Sample(static extra =>
        {
            const string name = "quad";
            var quad = U3dTestScenes.Quad(name, (uint)extra + MaxNodes);
            var empty = quad with { Positions = [], Name = "empty" };
            var writer = new U3dFileWriter(false);
            var file = writer.Add(writer.MeshDeclaration(quad, false)).Add(writer.MeshDeclaration(empty, true)).ToArray();
            var model = U3dModelReader.Read(file);
            return Array.Exists(model.Problems, static p => p.Contains("empty has no base mesh", StringComparison.Ordinal))
                && Array.Exists(model.Problems, static p => p.Contains("quad has resolution updates", StringComparison.Ordinal));
        });

    /// <summary>Parsing more framed blocks than the remaining budget stops exactly at the limit.</summary>
    [Test]
    public void BlockBudgetAppliesAcrossRegions() =>
        Gen.Int[0, MaxNodes].Sample(static remaining =>
        {
            var state = new U3dSceneBuilder { BlockCount = U3dReader.MaxBlocks - remaining };
            var block = U3dBuilder.Block((uint)U3dBlockType.MaterialResource, U3dBuilder.Text("one"));
            for (var i = 0; i <= remaining; i++)
            {
                U3dReader.ReadBlocks(block, state, false);
            }

            return state.Stopped && state.BlockCount == U3dReader.MaxBlocks && state.Resources.Count == remaining;
        });

    /// <summary>Optional bounds in a modifier chain precede the child count and must not be read as child blocks.</summary>
    [Test]
    public void ModifierBoundsPreserveChildAlignment() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (sphere, box, value) =>
        {
            const int sphereWords = 4;
            const int boxWords = 6;
            const uint hasBox = 2;
            var flags = (sphere ? 1U : 0U) | (box ? hasBox : 0U);
            var bounds = new byte[((sphere ? sphereWords : 0) + (box ? boxWords : 0)) * sizeof(uint)];
            Array.Fill(bounds, value);
            var material = U3dBuilder.Block((uint)U3dBlockType.MaterialResource, U3dBuilder.Text("material"));
            var data = U3dBuilder.Join(U3dBuilder.Text("AB"), U3dBuilder.Words(0, flags), bounds, U3dBuilder.Words(1), material);
            var file = new U3dBuilder().Add(U3dBuilder.Block((uint)U3dBlockType.ModifierChain, data)).ToArray();
            var model = U3dModelReader.Read(file);
            return model.Structure.Resources.Single().Name == "material" && model.Materials.Length == 0 && !model.IsComplete;
        });

    /// <summary>Defined units, node counts and resource names reach both the scene and its text description.</summary>
    [Test]
    public void SceneCountsMatchCompleteDeclarations() =>
        Gen.Select(Gen.Int[0, MaxNodes], Gen.Bool).Sample(static (count, units) =>
        {
            var builder = new U3dBuilder { Profile = units ? U3dBuilder.DefinedUnits : 0 };
            for (var i = 0; i < count; i++)
            {
                _ = builder.Add(U3dBuilder.Block((uint)U3dBlockType.GroupNode, U3dBuilder.NodeData(i.ToString(CultureInfo.InvariantCulture), [], [])));
            }

            const string name = "Paint";
            _ = builder.Add(U3dBuilder.Block((uint)U3dBlockType.MaterialResource, U3dBuilder.Text(name)));
            var scene = U3dReader.Read(builder.ToArray());
            var description = U3dSummary.Describe(scene);
            return scene.IsComplete && scene.CountNodes(U3dNodeKind.Group) == count && scene.CountNodes(U3dNodeKind.View) == 0
                && scene.CountResources(U3dBlockType.MaterialResource) == 1 && scene.Resources.Single().Name == name
                && scene.UnitsScalingFactor.Equals(units ? U3dBuilder.Millimetres : null) && scene.BlockCount < U3dReader.MaxBlocks
                && description.Contains(string.Create(CultureInfo.InvariantCulture, $"{count} scene node{(count == 1 ? string.Empty : "s")}"), StringComparison.Ordinal);
        });

    /// <summary>Declared extensions and references appear in the description even when their data cannot be used.</summary>
    [Test]
    public void KeepsUnsupportedDeclarationsInTheDescription() =>
        Gen.Byte.Sample(static suffix =>
        {
            var extension = string.Create(CultureInfo.InvariantCulture, $"Extension {suffix}");
            var file = new U3dBuilder()
                .Add(U3dBuilder.Block((uint)U3dBlockType.NewObjectType, U3dBuilder.Text(extension)))
                .Add(U3dBuilder.Block((uint)U3dBlockType.FileReference, U3dBuilder.Text("Other")))
                .Add(U3dBuilder.Block(suffix, []))
                .Add(U3dBuilder.Chain("Chain", 0, (uint)U3dReader.MaxChainModifiers + 1))
                .ToArray();
            var scene = U3dReader.Read(file);
            var description = U3dSummary.Describe(scene);
            return !scene.IsComplete && scene.Extensions.Single() == extension && description.Contains(extension, StringComparison.Ordinal)
                && Array.TrueForAll(scene.Problems, problem => description.Contains(problem, StringComparison.Ordinal));
        });

    /// <summary>Cutting a valid scene at a block boundary or inside a block never invents additional declarations.</summary>
    [Test]
    public void PrefixesContainOnlyOriginalNodes() =>
        Gen.UShort.Sample(static offset =>
        {
            var file = U3dBuilder.SampleModel();
            var original = U3dReader.Read(file);
            var prefix = file.AsMemory(0, offset % file.Length);
            var partial = U3dModelReader.Read(prefix);
            var nodes = partial.Structure.Nodes;
            return !partial.Structure.IsComplete && nodes.Length <= original.Nodes.Length
                && nodes.Select(static node => node.Name).SequenceEqual(original.Nodes.Take(nodes.Length).Select(static node => node.Name));
        });
}
