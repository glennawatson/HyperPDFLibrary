// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that attachment and signature descriptors reflect their raw file entries, including missing optional parameters.</summary>
public sealed class PdfDocumentAttachmentsFuzzTests
{
    /// <summary>The upper bound on opened documents per property.</summary>
    private const int Samples = 32;

    /// <summary>Each signature's index counts only signatures, and optional signed data is read without filling in missing fields.</summary>
    [Test]
    public void SignaturesCountOnlySignatureFields() =>
        FuzzShapes.Cycle(static shape => Gen.Select(FuzzInputs.Bytes, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (contents, detailed, present) =>
            {
                var bytes = Convert.ToHexString(contents);
                var details = detailed ? " /SubFilter /adbe.pkcs7.detached /Reason (approved) /M (D:19700101000000Z)" : string.Empty;
                var signed = string.Create(CultureInfo.InvariantCulture, $"<< /FT /Sig /V << /Contents <{bytes}> /ByteRange [0 {contents.Length}]{details} >> >>");
                const string missingRange = "<< /FT /Sig /V <<>> >>";
                var emptyForm = detailed ? " /AcroForm << /Fields [] >>" : string.Empty;
                var form = present ? $" /AcroForm << /Fields [null << /FT /Btn >> << /FT /Sig >> {signed} {missingRange}] >>" : emptyForm;
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build($"<< /Type /Catalog /Pages 2 0 R{form} >>", "<< /Type /Pages /Kids [] /Count 0 >>"),
                    null);
                var signatures = PdfDocumentAttachments.GetSignatures(document);
                if (!ReferenceEquals(signatures, PdfDocumentAttachments.GetSignatures(document)))
                {
                    return false;
                }

                if (!present)
                {
                    return signatures.Count == 0;
                }

                var first = signatures[0];
                var second = signatures[1];
                return signatures[^1].ByteRange.Length == 0 && first.Index == 0 && first.Contents.Length == 0 && first.ByteRange.Length == 0 && second.Index == 1
                    && second.Contents.AsSpan().SequenceEqual(contents) && second.ByteRange.AsSpan().SequenceEqual([0L, contents.Length])
                    && second.SubFilter == (detailed ? "adbe.pkcs7.detached" : string.Empty) && second.Reason == (detailed ? "approved" : string.Empty)
                    && second.SigningTime == (detailed ? DateTimeOffset.UnixEpoch : null);
            },
            iter: Samples);

    /// <summary>Unicode and legacy stream references are resolved independently of optional parameter fields.</summary>
    [Test]
    public void EmptyParametersRemainUnspecified() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (unicode, checksum, size) =>
            {
                var parameters = (checksum ? " /CheckSum <01>" : string.Empty) + (size ? " /Size 1" : string.Empty);
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build(
                        $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) null (b) << /AFRelationship /Unknown /EF << /{(unicode ? "UF" : "F")} 3 0 R >> >>] >> >> >>",
                        "<< /Type /Pages /Count 0 /Kids [] >>",
                        $"<< /Params <<{parameters} >> /Length 1 >>\nstream\nB\nendstream"),
                    null);
                var files = PdfDocumentAttachments.GetAttachments(document);
                var first = files[0];
                var second = files[1];
                return ReferenceEquals(files, PdfDocumentAttachments.GetAttachments(document)) && first.Name == "Attachment 1" && first.Index == 0 && first.Data is null
                    && second.Name == "Attachment 2" && second.Data is not null && second.Key == "b" && second.Relationship is null
                    && second.Size == (size ? 1 : null) && (checksum ? second.CheckSum is [1] : second.CheckSum is null);
            },
            iter: Samples);
}
