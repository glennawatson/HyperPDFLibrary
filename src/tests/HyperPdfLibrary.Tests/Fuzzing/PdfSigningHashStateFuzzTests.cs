// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the digest slots held by a signing lease and its lifetime.</summary>
public sealed class PdfSigningHashStateFuzzTests
{
    /// <summary>A slot is stable for its algorithm, distinct from other slots and unusable after the state is disposed.</summary>
    [Test]
    public void EachAlgorithmOwnsItsContext() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Enum<CmsDigestAlgorithm>(), Gen.Bool).Sample(static (bytes, digest, useShake) =>
        {
            using var state = new PdfSigningHashState();
            if (digest is CmsDigestAlgorithm.Unknown or CmsDigestAlgorithm.Shake128 or CmsDigestAlgorithm.Shake256)
            {
                try
                {
                    _ = state.Hash(digest);
                    return false;
                }
                catch (PdfException exception)
                {
                    return exception.Error == PdfError.Format;
                }
            }

            ref var slot = ref state.Hash(digest);
            if (CmsDigests.Status(digest) == CmsDigestStatus.Available)
            {
                var name = CmsDigests.HashName(digest);
                slot = IncrementalHash.CreateHash(name);
                slot.AppendData(bytes);
                if (!CryptographicOperations.FixedTimeEquals(state.Hash(digest)!.GetHashAndReset(), CryptographicOperations.HashData(name, bytes)))
                {
                    return false;
                }
            }

            var other = digest == CmsDigestAlgorithm.Sha256 ? CmsDigestAlgorithm.Sha384 : CmsDigestAlgorithm.Sha256;
            if (state.Hash(other) is not null)
            {
                return false;
            }

            if (useShake && Shake256.IsSupported)
            {
                state.Shake = new();
            }

            return true;
        });

    /// <summary>Neither kind of digest slot can be acquired after the state closes.</summary>
    [Test]
    public void ClosedStateRejectsNewLeases() =>
        Gen.Bool.Sample(static useShake =>
        {
            var state = new PdfSigningHashState();
            Parallel.Invoke(state.Dispose, state.Dispose);
            try
            {
                if (useShake)
                {
                    _ = state.Shake;
                }
                else
                {
                    _ = state.Hash(CmsDigestAlgorithm.Sha256);
                }

                return false;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        });
}
