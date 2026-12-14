// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the optimizer counts only successful writes and never closes its output.</summary>
public sealed class CountingStreamFuzzTests
{
    /// <summary>Both async overloads and both sync overloads forward the exact bytes and update the count.</summary>
    /// <param name="cancellationToken">Cancels writes.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task CountMatchesOutput(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                await using var target = new MemoryStream();
                var stream = new CountingStream(target);
                stream.Write(bytes, 0, bytes.Length);
                stream.Write(bytes.AsSpan());
                Func<byte[], int, int, CancellationToken, Task> writeSegment = stream.WriteAsync;
                await writeSegment(bytes, 0, bytes.Length, cancellationToken);
                await stream.WriteAsync(bytes, cancellationToken);
                stream.Flush();
                await stream.FlushAsync(cancellationToken);
                byte[] expected = [.. bytes, .. bytes, .. bytes, .. bytes];
                await Assert.That(target.ToArray().AsSpan().SequenceEqual(expected)).IsTrue();
                await Assert.That(stream.Written == target.Length && stream.Length == stream.Written && stream.Position == stream.Length).IsTrue();
                await Assert.That(stream.CanWrite && !stream.CanSeek && !stream.CanRead).IsTrue();
                await Assert.That(() => stream.Seek(0, SeekOrigin.End)).Throws<NotSupportedException>();
                await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
                await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
                await Assert.That(() => stream.Read(bytes, 0, 0)).Throws<NotSupportedException>();
                await stream.DisposeAsync();
                await Assert.That(target.CanWrite).IsTrue();
            });
}
