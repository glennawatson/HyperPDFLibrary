// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks optional revision IDs and nested field values in emitted XFDF.</summary>
public sealed class XfdfWriterFuzzTests
{
    /// <summary>Revision IDs are independent. An XML declaration may precede a rich text fragment but is not copied inside the field.</summary>
    [Test]
    public void IndependentIdsAndRichTextRoundTrip() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (value, original, modified, valid) =>
        {
            var text = $"entry-{value}";
            var rich = valid ? $"<?xml version='1.0'?><b>{text}</b>" : "<unclosed>";
            var data = new PdfInterchangeData { OriginalId = original ? text : null, ModifiedId = modified ? text : null, FileHref = $"{text}.pdf" };
            data.Fields.Add(new("group.first", [text]) { RichText = rich });
            data.Fields.Add(new("group.second", [text, text]));
            using var stream = new MemoryStream();
            XfdfWriter.Write(data, stream);
            stream.Position = 0;
            var result = XfdfReader.Read(stream, PdfInterchangeOptions.Default);
            var child = result.Fields[0];
            return result.FileHref == data.FileHref && result.OriginalId == data.OriginalId && result.ModifiedId == data.ModifiedId
                && child.Name == "group.first" && child.Value == text && result.Fields[1].Values.SequenceEqual([text, text])
                && (valid ? child.RichText is { } fragment && fragment.Contains(text, StringComparison.Ordinal) && !fragment.Contains("<?xml", StringComparison.Ordinal) : child.RichText is null);
        });
}
