// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks exact local time and offset across formatting, including destinations too short for the timestamp.</summary>
public sealed class PdfDateFuzzTests
{
    /// <summary>The longest UTC offset supported by DateTimeOffset, in minutes.</summary>
    private const int OffsetLimit = 840;

    /// <summary>Every truncated destination reports zero instead of a partial date, and larger buffers preserve the original offset.</summary>
    [Test]
    public void FormatFitsOrReportsZero() =>
        Gen.Select(Gen.Int, Gen.Int[-OffsetLimit, OffsetLimit]).Sample(static (seconds, minutes) =>
        {
            var local = DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(TimeSpan.FromMinutes(minutes));
            Span<byte> expected = new byte[PdfDate.MaxFormattedLength];
            Span<byte> buffer = new byte[PdfDate.MaxFormattedLength];
            var length = PdfDate.Format(local, expected);
            for (var capacity = 0; capacity <= buffer.Length; capacity++)
            {
                var written = PdfDate.Format(local, buffer[..capacity]);
                if (capacity < length ? written != 0 : written != length || !buffer[..written].SequenceEqual(expected[..length]))
                {
                    return false;
                }
            }

            return PdfDate.Parse(expected[..length]) is { } parsed && parsed.EqualsExact(local);
        });
}
