// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Writing;

/// <summary>Tests that a file too large for the writer is refused with the library's own error, not a general one.</summary>
public sealed class DocumentSizeLimitTests
{
    /// <summary>A string whose hexadecimal form, two characters a byte, is past the largest file the writer holds.</summary>
    private const int OversizedStringBytes = (1 << 27) + 1;

    /// <summary>Verifies that a document with a string that cannot fit in the file is a <see cref="PdfException"/>.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToArray_FileLargerThanTheLimit_ThrowsPdfException()
    {
        var builder = new PdfDocumentBuilder();
        var bytes = new byte[OversizedStringBytes];
        bytes.AsSpan().Fill(1);
        _ = builder.Add(PdfValue.FromString(bytes));

        await Assert.That(() => builder.ToArray()).Throws<PdfException>();
    }
}
