// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recognition of an extension against all fields of its identifier and chain.</summary>
public sealed class U3dExtensionDecoderFuzzTests
{
    /// <summary>The number of bytes in the extension GUID.</summary>
    private const int IdentifierBytes = 16;

    /// <summary>The number of generated replacement declaration types.</summary>
    private const int Samples = 16;

    /// <summary>The declared type is registered only for a complete, matching GUID with a continuation type.</summary>
    [Test]
    public void RegistersOnlyMatchingExtensions() =>
        Gen.Byte.Sample(
            static suffix =>
            {
                var block = new U3dFileWriter(false).FreeFormType();
                var position = 0;
                var bytes = U3dFrames.Next(block, ref position)!.Value.Data.ToArray();
                var chain = sizeof(ushort) + BinaryPrimitives.ReadUInt16LittleEndian(bytes);
                var declaration = chain + sizeof(uint) + IdentifierBytes;
                var type = 0x100U + suffix;
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(declaration), type);
                var complete = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                U3dExtensionDecoder.Read(bytes, complete);
                if (complete.FreeFormDeclarationType != type || complete.FreeFormContinuationType != U3dFileWriter.FreeFormContinuation)
                {
                    return false;
                }

                for (var index = chain; index < declaration; index++)
                {
                    bytes[index] ^= 1;
                    if (!Rejected(bytes))
                    {
                        return false;
                    }

                    bytes[index] ^= 1;
                }

                var continuations = declaration + sizeof(uint);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(continuations), 0);
                return Rejected(bytes) && Rejected(bytes.AsMemory(0, continuations));
            },
            iter: Samples);

    /// <summary>Reads a declaration into a fresh model.</summary>
    /// <param name="bytes">The extension's data.</param>
    /// <returns>Whether it records a problem without registering either type.</returns>
    private static bool Rejected(ReadOnlyMemory<byte> bytes)
    {
        var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
        U3dExtensionDecoder.Read(bytes, builder);
        return builder.Problems.Length != 0 && builder.FreeFormDeclarationType == 0 && builder.FreeFormContinuationType == 0;
    }
}
