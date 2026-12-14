// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks complete and truncated node declarations under every supported view projection.</summary>
public sealed class U3dNodeDecoderFuzzTests
{
    /// <summary>The number of generated node names and transforms.</summary>
    private const int Samples = 12;

    /// <summary>Every prefix short of a full view is rejected. A complete view preserves its parent and layers.</summary>
    [Test]
    public void ViewProjectionAndLayersRequireTheWholeNode() =>
        Gen.Byte.Sample(
            static distance =>
            {
                var writer = new U3dFileWriter(false);
                var parent = new U3dParent("parent", Matrix4x4.CreateTranslation(distance, 1, 0));
                var name = new string('v', distance + 1);
                byte[][] blocks =
                [
                    writer.OnePointView(name, "view", parent),
                    writer.PerspectiveView(name, "view", 1, distance + 1, 1, parent),
                    writer.OrthographicView(name, "view", 1, distance + 1, 1, parent),
                ];
                foreach (var block in blocks)
                {
                    if (!U3dResourceDecoderFuzzTests.Check(block, static (data, builder) => U3dNodeDecoder.Read(U3dNodeKind.View, data, builder), b => b.Nodes.SingleOrDefault()?.Name == name))
                    {
                        return false;
                    }
                }

                var limited = new U3dModelBuilder(U3dLimits.Default with { MaxNodes = 0 }, true, CancellationToken.None);
                U3dNodeDecoder.Read(U3dNodeKind.View, ReadOnlyMemory<byte>.Empty, limited);
                return limited.Nodes.Count == 0 && limited.Problems.Length != 0;
            },
            iter: Samples);
}
