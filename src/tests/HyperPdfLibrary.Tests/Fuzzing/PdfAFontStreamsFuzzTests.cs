// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how validation distinguishes an unreadable font stream from cancellation.</summary>
public sealed class PdfAFontStreamsFuzzTests
{
    /// <summary>Both the array and pooled decoder return empty data for a closed backing file. Cancellation is not a recoverable read failure.</summary>
    [Test]
    public void ClosedSourcesAreEmptyAndCancellationPropagates() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, closed, cancelled) =>
        {
            var stream = closed ? ClosedStream(value) : new PdfStream(new(null), [value]);
            using var budget = FuzzInputs.Budget();
            if (cancelled)
            {
                budget.Cancel();
            }

            var buffer = default(PooledBuffer);
            try
            {
                var array = PdfAFontStreams.TryDecode(stream, budget.Token, out var bytes);
                var pooled = PdfAStreams.TryDecode(stream, ref buffer, budget.Token);
                return !cancelled && array != closed && pooled == array && bytes.AsSpan().SequenceEqual(buffer.WrittenSpan)
                    && (closed ? bytes.Length == 0 : bytes is [var actual] && actual == value);
            }
            catch (OperationCanceledException ex)
            {
                return cancelled && ex.CancellationToken == budget.Token;
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>Only the documented parser and decoder failures represent unreadable data.</summary>
    [Test]
    public void DataErrorsDoNotIncludeUnrelatedExceptions() =>
        Gen.Byte.Sample(static index =>
        {
            Exception[] errors = [new InvalidDataException(), new PdfException(PdfError.Format, "Bad data"), new ArgumentException(), new InvalidOperationException(),
                new NotSupportedException(), new FormatException(), new OverflowException(), new OperationCanceledException(), new IOException()];
            var error = errors[index % errors.Length];
            return PdfAFontStreams.IsReadFailure(error) == (error is not (OperationCanceledException or IOException) || error is InvalidDataException);
        });

    /// <summary>A byte index outside a glyph table raises a runtime indexing exception, which is a data failure.</summary>
    [Test]
    public void MissingTableEntryIsAReadFailure() =>
        Gen.Byte.Sample(static index =>
        {
            byte[] table = [index];
            try
            {
                return table[index] == 0 && index == 0;
            }
            catch (IndexOutOfRangeException ex)
            {
                return index != 0 && PdfAFontStreams.IsReadFailure(ex);
            }
        });

    /// <summary>Creates a PDF stream whose backing file has already closed.</summary>
    /// <param name="value">The byte originally stored in the file.</param>
    /// <returns>The stream with no remaining access to the byte.</returns>
    internal static PdfStream ClosedStream(byte value)
    {
        using var memory = new MemoryStream([value]);
        using var source = new StreamPdfByteSource(memory);
        return new(new(null), source, 0, 1, default, false);
    }
}
