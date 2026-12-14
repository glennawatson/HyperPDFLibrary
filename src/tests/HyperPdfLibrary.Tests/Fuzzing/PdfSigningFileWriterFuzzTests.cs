// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the byte ranges against the actual locations of the signature delimiters in the output.</summary>
public sealed class PdfSigningFileWriterFuzzTests
{
    /// <summary>The byte range placeholder left by the dictionary writer.</summary>
    private const string Range = "[0 1111111111 2222222222 3333333333]";

    /// <summary>Incomplete reservations, missing range placeholders and invalid caller bounds are rejected before any bytes change.</summary>
    [Test]
    public void IncompleteReservationIsNeverPatched() =>
        Gen.Select(Gen.Byte, Gen.OneOf("no contents", "/Contents <", "/Contents <12>", "/Contents <00>"), Gen.Bool, Gen.Bool)
            .Sample(
                static (prefix, reservation, badStart, badCapacity) =>
                {
                    var text = $"{new string(' ', prefix)}{reservation}";
                    var file = Encoding.ASCII.GetBytes(text);
                    try
                    {
                        _ = PdfSigningFileWriter.Prepare(file, badStart ? file.Length + 1 : prefix, badCapacity ? -1 : 1, CancellationToken.None);
                        return false;
                    }
                    catch (PdfException exception)
                    {
                        return exception.Error == PdfError.Format && Encoding.ASCII.GetString(file) == text;
                    }
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Only the selected reservation changes. A placeholder in the previous revision is not the one to patch.</summary>
    /// <param name="cancellationToken">Cancels preparing or filling the reservation.</param>
    [Test]
    public void OffsetsSelectOnlyTheNewSignature(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(
            (value, tail) =>
            {
                const string Contents = "/Contents <";
                const int HexDigitsPerByte = 2;
                const int Delimiters = 2;
                var zeros = new string('0', value.Length * HexDigitsPerByte);
                var prefix = Encoding.ASCII.GetBytes($"{Range} {Contents}{zeros}>\n");
                var header = "[0 1111111111 2222222222 3333333333] /Contents <bad> /Contents <"u8;
                var suffix = Encoding.ASCII.GetBytes($"{zeros}>{new string(' ', tail)}");
                byte[] file = [.. prefix, .. header, .. suffix];
                var prepared = PdfSigningFileWriter.Prepare(file, prefix.Length, value.Length, cancellationToken);
                var start = prefix.Length + header.Length - 1;
                var end = start + zeros.Length + Delimiters;
                var expected = string.Create(CultureInfo.InvariantCulture, $"[0 {start:D10} {end:D10} {tail:D10}]");
                var previous = file.ToArray();
                return prepared.ContentsStart == start && prepared.ContentsEnd == end
                    && Encoding.ASCII.GetString(file, prefix.Length, Range.Length) == expected && file.AsSpan().StartsWith(prefix)
                    && !PdfSigningFileWriter.TryWriteContents(prepared, [.. value, 0], cancellationToken) && previous.AsSpan().SequenceEqual(file)
                    && PdfSigningFileWriter.TryWriteContents(prepared, value, cancellationToken) && previous.AsSpan(0, start + 1).SequenceEqual(file.AsSpan(0, start + 1))
                    && previous.AsSpan(end - 1).SequenceEqual(file.AsSpan(end - 1)) && Encoding.ASCII.GetString(file, start + 1, zeros.Length) == Convert.ToHexString(value);
            },
            iter: FuzzInputs.CombinedCases);
}
