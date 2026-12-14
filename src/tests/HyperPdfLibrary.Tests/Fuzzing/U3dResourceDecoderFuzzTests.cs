// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independently framed resources and truncation at every field boundary.</summary>
public sealed class U3dResourceDecoderFuzzTests
{
    /// <summary>The number of samples used when checking every prefix of each resource.</summary>
    private const int Samples = 12;

    /// <summary>The number of shader lists, shader layers and view passes in a multi-part resource.</summary>
    private const int Pair = 2;

    /// <summary>A variable-length root must leave enough bytes for the other fields of the pass.</summary>
    [Test]
    public void ViewWithIncompleteFogIsNotPublished() =>
        Gen.Byte.Sample(static suffix =>
        {
            const int minimumName = 40;
            var name = new string('R', minimumName + suffix);
            var data = new U3dValueWriter(true).String("view").U32(1).String(name).ToArray();
            var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
            U3dResourceDecoder.ReadViewResource(data, builder);
            return builder.ViewResources.Count == 0 && builder.Problems.Single().Contains("cut short", StringComparison.Ordinal);
        });

    /// <summary>Complete resources keep their names and attributes; short prefixes never publish partial resources.</summary>
    [Test]
    public void PublishesOnlyCompleteResources() =>
        Gen.Select(Gen.Byte, Gen.Enum<U3dLightKind>()).Sample(
            static (value, kind) =>
            {
                var writer = new U3dFileWriter(false);
                var name = new string('S', value + 1);
                var opacity = (float)value / byte.MaxValue;
                return Check(writer.Material(name, Vector3.One, Vector3.UnitY, opacity), U3dResourceDecoder.ReadMaterial, b => b.Materials.SingleOrDefault()?.Name == name)
                    && Check(writer.Shader(name, value, "Mat", "Layer 1", "Layer 2"), U3dResourceDecoder.ReadShader, static b => b.Shaders.SingleOrDefault()?.Textures.Length == Pair)
                    && Check(writer.Light(name, 1, (byte)kind, Vector3.One, value), U3dResourceDecoder.ReadLight, b => b.Lights.SingleOrDefault()?.Kind == kind)
                    && Check(writer.ShadingModifier(name, ["Shader"], []), U3dResourceDecoder.ReadShading, static b => b.Shadings.SingleOrDefault()?.Lists.Length == Pair)
                    && Check(writer.ViewResource(name, Pair), U3dResourceDecoder.ReadViewResource, b => b.ViewResources.SingleOrDefault()?.Name == name);
            },
            iter: Samples);

    /// <summary>Checks a resource body independently of other resources in a scene.</summary>
    /// <param name="block">The block containing the complete body.</param>
    /// <param name="decode">The resource decoder.</param>
    /// <param name="published">Whether the expected resource has been published.</param>
    /// <returns>Whether truncation drops the resource and reports a problem.</returns>
    internal static bool Check(byte[] block, Action<ReadOnlyMemory<byte>, U3dModelBuilder> decode, Func<U3dModelBuilder, bool> published)
    {
        var at = 0;
        var data = U3dFrames.Next(block, ref at)!.Value.Data;
        for (var length = 0; length <= data.Length; length++)
        {
            var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
            decode(data[..length], builder);
            if (published(builder) != (length == data.Length) || (length < data.Length && builder.Problems.Length == 0))
            {
                return false;
            }
        }

        return true;
    }
}
