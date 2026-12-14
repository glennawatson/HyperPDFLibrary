// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks file identifier preservation at the PDF 2.0 length boundary.</summary>
public sealed class Pdf20ConversionVersionFuzzTests
{
    /// <summary>The shortest permitted file identifier string.</summary>
    private const int MinimumLength = 16;

    /// <summary>The identifier array holds the permanent and updating identifiers.</summary>
    private const int IdCount = 2;

    /// <summary>There must be exactly two strings, neither shorter than 16 octets.</summary>
    [Test]
    public void RetainsOnlyCompleteIdentifiers() =>
        Gen.Select(Gen.Int[0, IdCount + 1], Gen.Int[MinimumLength - 1, MinimumLength + 1], Gen.Bool).Sample(
            static (count, length, strings) =>
            {
                using var document = PdfDocumentReader.Open(Pdf20TestPdf.Plain(), null);
                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                var ids = new PdfArray(session.Store);
                for (var i = 0; i < count; i++)
                {
                    ids.Add(strings || i == 0 ? PdfValue.FromString(new byte[length]) : PdfValue.FromInteger(i));
                }

                session.Store.Trailer.Set(KnownName.ID, PdfValue.FromArray(ids));
                Pdf20ConversionVersion.Apply(session);
                var retained = count == IdCount && strings && length >= MinimumLength;
                return session.Store.Version == "2.0" && session.Store.Trailer.ContainsKey(KnownName.ID) == retained
                    && (!retained || ids == session.Store.Trailer.GetArray(KnownName.ID))
                    && Array.Exists(session.GetChanges(), static note => note.Clause == "7.5.5") != retained;
            });
}
