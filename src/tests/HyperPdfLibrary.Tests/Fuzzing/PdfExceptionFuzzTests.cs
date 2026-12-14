// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that PDF errors preserve the information supplied by the caller.</summary>
public sealed class PdfExceptionFuzzTests
{
    /// <summary>Each constructor retains the given details and leaves omitted details at their defaults.</summary>
    [Test]
    public void ConstructorsPreserveDetails() =>
        Gen.Select(Gen.Enum<PdfError>(), Gen.String, Gen.String).Sample(static (error, message, handler) =>
        {
            var empty = new PdfException();
            var simple = new PdfException(message);
            var nested = new PdfException(message, simple);
            var classified = new PdfException(error, message);
            var protectedFile = new PdfException(error, message, handler);
            return empty.Error == PdfError.Unknown && empty.SecurityHandler is null && empty.InnerException is null
                && simple.Error == PdfError.Unknown && simple.Message == message
                && nested.Message == message && ReferenceEquals(nested.InnerException, simple)
                && classified.Error == error && classified.Message == message && classified.SecurityHandler is null
                && protectedFile.Error == error && protectedFile.Message == message && protectedFile.SecurityHandler == handler;
        });
}
