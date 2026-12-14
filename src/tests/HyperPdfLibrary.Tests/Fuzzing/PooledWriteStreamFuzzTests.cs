// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pooled stream growth, snapshots, unsupported operations and reuse after disposal.</summary>
public sealed class PooledWriteStreamFuzzTests
{
    /// <summary>Writing in chunks or one byte at a time gives an independent snapshot that survives reset.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task WritesAndReuse(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var stream = new PooledWriteStream(1);
                foreach (var value in bytes)
                {
                    stream.WriteByte(value);
                }

                stream.Write(bytes, 0, bytes.Length);
                await stream.WriteAsync(bytes, cancellationToken);
                stream.Flush();
                byte[] expected = [.. bytes, .. bytes, .. bytes];
                var copy = stream.ToArray();
                await Assert.That(copy.AsSpan().SequenceEqual(expected)).IsTrue();
                await Assert.That(stream.Length == copy.Length && stream.Position == copy.Length && stream.CanWrite && !stream.CanRead && !stream.CanSeek).IsTrue();
                stream.Reset();
                await Assert.That(stream.Length == 0 && stream.WrittenSpan.IsEmpty).IsTrue();
                await stream.DisposeAsync();
                await Assert.That(stream.CanWrite).IsFalse();
                await Assert.That(() => stream.ToArray()).Throws<ObjectDisposedException>();
                await using (stream)
                {
                    stream.Reset();
                    stream.WriteByte(1);
                    await Assert.That(stream.WrittenSpan.Length == 1 && stream.WrittenSpan[0] == 1).IsTrue();
                }

                await Assert.That(copy.AsSpan().SequenceEqual(expected)).IsTrue();
            });

    /// <summary>Reads, seeks and attempts to set the length or position cannot change the stream.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task CannotSeekOrRead() =>
        Gen.Byte.SampleAsync(static async value =>
        {
            await using var stream = new PooledWriteStream();
            await Assert.That(() => stream.Seek(value, SeekOrigin.Begin)).Throws<NotSupportedException>();
            await Assert.That(() => stream.Position = value).Throws<NotSupportedException>();
            await Assert.That(() => stream.SetLength(value)).Throws<NotSupportedException>();
            await Assert.That(() => stream.Read(new byte[1], 0, 1)).Throws<NotSupportedException>();
            await Assert.That(stream.Length).IsEqualTo(0L);
        });
}
