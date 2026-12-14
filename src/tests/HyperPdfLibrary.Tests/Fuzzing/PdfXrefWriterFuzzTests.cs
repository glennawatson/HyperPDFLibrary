// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks incremental file identifiers and the boundary at which an update may be appended.</summary>
public sealed class PdfXrefWriterFuzzTests
{
    /// <summary>Byte sources and spans must choose the same stable original identifier and content digest.</summary>
    [Test]
    public void OriginalIdSurvivesAndSecondIdDescribesContent() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (data, haveId, encrypted, streamed) =>
        {
            var original = new PdfDictionary(null);
            if (haveId)
            {
                original.Set(KnownName.ID, PdfValue.FromArray(new(null, [PdfValue.FromString(data)])));
            }

            var updated = new PdfDictionary(null);
            if (streamed)
            {
                using var file = new MemoryPdfByteSource(data);
                PdfXrefWriter.SetFileId(updated, original, file, encrypted);
            }
            else
            {
                PdfXrefWriter.SetFileId(updated, original, data, encrypted);
            }

            var pair = updated.GetArray(KnownName.ID);
            if (encrypted && !haveId)
            {
                return pair is null;
            }

            var digest = new byte[Md5.HashLength];
            _ = Md5.HashData(data, digest);
            return CryptographicOperations.FixedTimeEquals(pair!.Get(0).AsStringBytes(), haveId ? data : digest)
                && CryptographicOperations.FixedTimeEquals(pair.Get(1).AsStringBytes(), digest);
        });
}
