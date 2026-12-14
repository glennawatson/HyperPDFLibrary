// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a form field which cannot show anything stops a PDF 2.0 copy.</summary>
public sealed class Pdf20FormAppearanceFuzzTests
{
    /// <summary>The number of generated forms to convert.</summary>
    private const int Samples = 8;

    /// <summary>A checkbox with no saved appearance is refused, as checkboxes are not redrawn.</summary>
    [Test]
    public void UndrawableFieldsRefuseTheCopy() =>
        Gen.Bool.Sample(
            static needsAppearances =>
            {
                var request = needsAppearances ? "/NeedAppearances true" : "/XFA []";
                var file = MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] {request} >> >>",
                    "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >>",
                    "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
                    "<< /Type /Annot /Subtype /Widget /FT /Btn /T (Field) /Rect [0 0 10 10] /P 3 0 R >>");
                using var document = PdfDocumentReader.Open(file, null);
                using var output = new MemoryStream();
                var result = Pdf20Converter.SaveAsPdf20(document, output);
                return !result.Converted && output.Length == 0;
            },
            iter: Samples);
}
