// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which font decoding errors the font loader may replace with a fallback.</summary>
public sealed class FontLoadErrorsFuzzTests
{
    /// <summary>Data and format failures permit fallback, while cancellation and unrelated I/O failures propagate.</summary>
    [Test]
    public void OnlyDataFailuresPermitFallback() => Gen.Byte.Sample(static value =>
    {
        var message = $"Font {value}";
        Exception[] data =
        [
            new InvalidDataException(message), new PdfException(message), new ArgumentException(message), new InvalidOperationException(message),
            new NotSupportedException(message), new FormatException(message), new OverflowException(message),
        ];
        try
        {
            _ = data[data.Length + value];
            return false;
        }
        catch (IndexOutOfRangeException error)
        {
            return FontLoadErrors.IsDamagedData(error) && Array.TrueForAll(data, FontLoadErrors.IsDamagedData) && !FontLoadErrors.IsDamagedData(new OperationCanceledException(message))
                && !FontLoadErrors.IsDamagedData(new IOException(message));
        }
    });
}
