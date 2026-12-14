// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the contents and numbering of optional streams, annotation references and file identifiers in FDF.</summary>
public sealed class FdfDocumentWriterFuzzTests
{
    /// <summary>Without a modified identifier, both elements of the file identifier array are the original bytes.</summary>
    [Test]
    public void UnmodifiedFileRepeatsOriginalId() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var id = Convert.ToHexString(bytes);
            var result = FdfReader.Read(FdfWriter.Write(new() { OriginalId = id }));
            return result.OriginalId == id && result.ModifiedId == id;
        });

    /// <summary>Single named values stay PDF names rather than text, and an invalid original ID does not emit a partial ID array.</summary>
    [Test]
    public void FieldNamesAndInvalidIdsStayDistinct() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, isName, invalidId) =>
        {
            var data = new PdfInterchangeData { OriginalId = invalidId ? "00X1" : null, ModifiedId = "FF" };
            var name = $"Option {value}";
            data.Fields.Add(new("Group.", [name]) { ValueIsName = isName });
            var result = FdfReader.Read(FdfWriter.Write(data));
            var field = result.Fields.Single();
            return field.Name == "Group" && field.Value == name && field.ValueIsName == isName && result.OriginalId is null && result.ModifiedId is null;
        });

    /// <summary>A differences stream must not shift the attachments, pop-ups or reply references onto the wrong object.</summary>
    [Test]
    public void AuxiliaryObjectsRemainAssociated() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, differences, explicitType) =>
        {
            const string ParentName = "Record";
            var original = Convert.ToHexString(bytes);
            var date = DateTimeOffset.UnixEpoch.AddDays(bytes.Length);
            var data = new PdfInterchangeData
            {
                Differences = differences ? new byte[] { 0, 1 } : [],
                OriginalId = original,
                ModifiedId = explicitType ? "FF" : "XY",
                JavaScript = new("before", "after", "ready", ["one", "two"]),
            };
            var annotation = new PdfInterchangeAnnotation("FileAttachment")
            {
                Name = ParentName,
                CreationDate = date,
                Attachment = new("item.bin", bytes, "Attachment", "application/octet-stream"),
                Popup = new(0, new(0, 0, 1, 1), true),
                IsOpen = false,
            };
            data.Annotations.Add(annotation);
            var kind = explicitType ? "Group" : null;
            data.Annotations.Add(new("Text") { Name = "Reply", InReplyTo = ParentName, ReplyType = kind, IsOpen = true });
            var result = FdfReader.Read(FdfWriter.Write(data));
            var parent = result.Annotations[0];
            var reply = result.Annotations[1];
            return result.OriginalId == original && result.ModifiedId == (explicitType ? "FF" : original)
                && result.Differences.Span.SequenceEqual(data.Differences.Span) && result.JavaScript!.Document.SequenceEqual(data.JavaScript.Document)
                && parent.Attachment!.Data.AsSpan().SequenceEqual(bytes) && parent.Popup == annotation.Popup && parent.CreationDate == date
                && reply.InReplyTo == ParentName && reply.ReplyType == (kind ?? "R") && reply.IsOpen == true;
        });
}
