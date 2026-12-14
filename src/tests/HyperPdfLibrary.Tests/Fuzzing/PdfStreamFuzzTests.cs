// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks raw stream views, copies and range validation for array- and file-backed data.</summary>
public sealed class PdfStreamFuzzTests
{
    /// <summary>The number of large streams to truncate.</summary>
    private const int DirectReadSamples = 8;

    /// <summary>A stream can become shorter after opening. The asynchronous copy must not return a zero-filled tail.</summary>
    /// <param name="cancellationToken">Cancels reading the stream.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task TruncatedBackingStreamIsRejected(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async extra =>
            {
                const int DirectReadPages = 16;
                var length = (StreamPdfByteSource.PageSize * DirectReadPages) + extra;
                await using var backing = new MemoryStream();
                backing.SetLength(length);
                using var source = new StreamPdfByteSource(backing);
                var stream = new PdfStream(new(null), source, 0, length, default, false);
                backing.SetLength(extra);
                await Assert.That(async () => await stream.CopyRawDataAsync(cancellationToken)).Throws<EndOfStreamException>();
            },
            iter: DirectReadSamples);

    /// <summary>Each way to back a stream exposes the same range, with no access to adjacent bytes.</summary>
    /// <param name="cancellationToken">Cancels asynchronous copies.</param>
    /// <returns>The property task.</returns>
    [Test]
    public Task RangeCopiesAgree(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(async bytes =>
        {
            byte[] padded = [1, .. bytes, 1];
            var id = new PdfObjectId(1, 0);
            using var memory = new MemoryPdfByteSource(padded);
            await using var backing = new MemoryStream(padded);
            using var stream = new StreamPdfByteSource(backing);
            PdfStream[] streams = [new(new(null), padded, 1, bytes.Length, id, false), new(new(null), memory, 1, bytes.Length, id, false), new(new(null), stream, 1, bytes.Length, id, false)];
            foreach (var item in streams)
            {
                await Assert.That(item.Id).IsEqualTo(id);
                await Assert.That(item.RawLength).IsEqualTo(bytes.Length);
                await Assert.That(item.IsEncrypted).IsFalse();
                var copy = await item.CopyRawDataAsync(cancellationToken);
                await Assert.That(copy.AsSpan().SequenceEqual(bytes)).IsTrue();
                await Assert.That(item.TryGetArray(out var segment)).IsEqualTo(item != streams[^1]);
                await Assert.That(segment.Array is null || segment.AsSpan().SequenceEqual(bytes)).IsTrue();
                await Assert.That(item.CachedIccProfile).IsNull();
                await Assert.That(item.PublishIccProfile(IccTransform.Unsupported)).IsSameReferenceAs(IccTransform.Unsupported);
                await Assert.That(item.CachedIccProfile).IsSameReferenceAs(IccTransform.Unsupported);
            }
        });

    /// <summary>The declared stream range is validated before any lease, including when offset plus length would overflow.</summary>
    [Test]
    public void ConstructorsRejectInvalidRanges() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            using var source = new MemoryPdfByteSource(bytes);
            return Invalid(() => new PdfStream(new(null), bytes, -1, 1, default, false))
                && Invalid(() => new PdfStream(new(null), bytes, 1, -1, default, false))
                && Invalid(() => new PdfStream(new(null), source, long.MaxValue, 1, default, false))
                && Invalid(() => new PdfStream(new(null), source, -1, 1, default, false))
                && Invalid(() => new PdfStream(new(null), source, 0, -1, default, false))
                && Invalid(static () => new PdfStream(new(null), null!));
        });

    /// <summary>Checks that a rejected range or absent buffer reports a bad constructor argument.</summary>
    /// <param name="create">Creates the stream.</param>
    /// <returns>Whether the invalid argument was rejected.</returns>
    private static bool Invalid(Func<PdfStream> create)
    {
        try
        {
            _ = create();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
