// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks line annotations through both FDF dictionary writers: serialising a file and applying it to a document.</summary>
public sealed class FdfAnnotationWriterFuzzTests
{
    /// <summary>Line endings occupy fixed positions. If only one is given, the other becomes None, not a copy of its neighbour.</summary>
    [Test]
    public void LoneLineEndingRetainsItsPosition() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (coord, head, tail, import) =>
        {
            var data = new PdfInterchangeData();
            var line = new PdfInterchangeAnnotation("Line") { Head = head ? "Square" : null, Tail = tail ? "Circle" : null, Line = new float[] { 0, 0, coord, 1 } };
            data.Annotations.Add(line);
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            PdfInterchangeAnnotation result;
            if (import)
            {
                _ = PdfInterchange.Import(document, data);
                result = PdfInterchange.Export(document, PdfInterchangeContent.Annotations).Annotations.Single();
            }
            else
            {
                result = FdfReader.Read(FdfWriter.Write(data)).Annotations.Single();
            }

            var unset = head || tail ? "None" : null;
            return result.Head == (line.Head ?? unset) && result.Tail == (line.Tail ?? unset) && result.Line.Span.SequenceEqual(line.Line.Span);
        });
}
