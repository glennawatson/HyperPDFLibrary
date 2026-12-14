// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that export identifies the original and updated revisions from the two trailer entries in order.</summary>
public sealed class InterchangeExporterFuzzTests
{
    /// <summary>An empty array means both IDs are absent. A single ID is not reused as the modified ID.</summary>
    [Test]
    public void TrailerIdsKeepTheirPositions() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (id, first, second) =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var ids = new PdfArray(document.Objects);
            if (first)
            {
                ids.Add(PdfValue.FromString(id));
                if (second)
                {
                    ids.Add(PdfValue.FromString([.. id, 1]));
                }
            }

            document.Objects.Trailer.Set(KnownName.ID, PdfValue.FromArray(ids));
            var data = PdfInterchange.Export(document, PdfInterchangeContent.Fields);
            var original = Convert.ToHexString(id);
            return data.OriginalId == (first ? original : null) && data.ModifiedId == (first && second ? $"{original}01" : null);
        });
}
