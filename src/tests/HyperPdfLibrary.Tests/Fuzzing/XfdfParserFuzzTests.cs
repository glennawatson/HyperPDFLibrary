// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how XFDF children are bound to their parent fields and annotations.</summary>
public sealed class XfdfParserFuzzTests
{
    /// <summary>Compression is undone after text decoding, for both permitted encodings.</summary>
    [Test]
    public void CompressedAttachmentKeepsDecodedBytes() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, base64) =>
        {
            using var stream = new MemoryStream();
            using (var compressed = new ZLibStream(stream, CompressionLevel.Fastest, true))
            {
                compressed.Write(bytes);
            }

            var compressedBytes = stream.ToArray();
            var encoding = base64 ? "base64" : "hex";
            var encoded = base64 ? Convert.ToBase64String(compressedBytes) : Convert.ToHexString(compressedBytes);
            var xml = $"<xfdf><annots><fileattachment><data filter='FlateDecode' encoding='{encoding}'>{encoded}</data></fileattachment></annots></xfdf>";
            var parsed = XfdfReader.Read(Encoding.UTF8.GetBytes(xml));
            return parsed.Annotations.Single().Attachment is { } attachment && attachment.Data.AsSpan().SequenceEqual(bytes);
        });

    /// <summary>Unknown elements consume their whole subtree without losing the next sibling.</summary>
    [Test]
    public void UnknownChildrenDoNotReplaceRecognisedSiblings() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (page, hasRect) =>
        {
            var rect = hasRect ? "rect='0,1,2,3'" : string.Empty;
            var xml = $"""
                <xfdf>
                  <unknown><f href='ignored'/></unknown><f href='report.pdf'/>
                  <fields><ignored/><field><value>ignored</value></field>
                    <field name='parent'><field name='empty'><value-richtext/></field>
                    <field name='leaf'><value-richtext><b>bold</b></value-richtext><x><value>ignored</value></x></field></field></fields>
                  <annots><unknown/><ink page='{page}'><inklist><other/><GESTURE>1;{page}</GESTURE></inklist>
                    <popup {rect}/><vertices>0,{page}</vertices><other><contents>ignored</contents></other>
                    <contents>note</contents><defaultstyle>style</defaultstyle><defaultappearance>da</defaultappearance><contents-richtext/></ink>
                    <text/></annots>
                </xfdf>
                """;
            var data = XfdfReader.Read(Encoding.UTF8.GetBytes(xml));
            var field = data.Fields.Single();
            var ink = data.Annotations[0];
            return data.FileHref == "report.pdf" && field.Name == "parent.leaf" && field.Value is null && field.RichText == "<b>bold</b>"
                && data.Annotations.Count == 2 && data.Annotations[1].Subtype == "Text" && ink.Page == page && ink.Contents == "note"
                && ink.DefaultStyle == "style" && ink.DefaultAppearance == "da" && ink.RichContents is null
                && ink.Gestures.Span[0].Span.SequenceEqual([1, page]) && ink.Vertices.Span.SequenceEqual([0, page])
                && (hasRect ? ink.Popup is { IsOpen: false } popup && popup.Page == page : ink.Popup is null);
        });

    /// <summary>Each attachment uses its own name, encoding and data, including an absent name and invalid data.</summary>
    [Test]
    public void AttachmentsDoNotInheritEarlierAttributes() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, base64) =>
        {
            var encoding = base64 ? "encoding='BASE64'" : string.Empty;
            var text = base64 ? Convert.ToBase64String(bytes) : Convert.ToHexString(bytes);
            var xml = $"""
                <xfdf><annots>
                <fileattachment file='one.bin' description='one'><data {encoding} MIME-type='application/octet-stream'>{text}</data></fileattachment>
                <fileattachment><data>{Convert.ToHexString(bytes)}</data></fileattachment>
                <fileattachment><data {encoding}>!</data></fileattachment>
                </annots></xfdf>
                """;
            var annotations = XfdfReader.Read(Encoding.UTF8.GetBytes(xml)).Annotations;
            return annotations[0].Attachment is { FileName: "one.bin", Description: "one", MimeType: "application/octet-stream" } named
                && named.Data.AsSpan().SequenceEqual(bytes) && annotations[1].Attachment is { FileName.Length: 0, Description: null, MimeType: null } unnamed
                && unnamed.Data.AsSpan().SequenceEqual(bytes) && annotations[2].Attachment is null;
        });
}
