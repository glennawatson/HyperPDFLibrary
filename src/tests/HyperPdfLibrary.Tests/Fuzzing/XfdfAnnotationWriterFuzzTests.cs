// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the XML representation of optional annotation values, especially false and zero versus missing.</summary>
public sealed class XfdfAnnotationWriterFuzzTests
{
    /// <summary>Unknown annotation types are omitted, while typed dates, geometry and false values survive a write and read.</summary>
    [Test]
    public void OptionalValuesRemainDistinctFromAbsence() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (number, present, open) =>
        {
            var data = new PdfInterchangeData();
            var date = DateTimeOffset.UnixEpoch.AddDays(number);
            var source = new PdfInterchangeAnnotation("Text")
            {
                Page = number,
                Rect = present ? new(0, 0, number, number) : null,
                Date = present ? date : null,
                CreationDate = present ? date.AddDays(1) : null,
                InteriorColor = present ? number : null,
                IsOpen = present ? open : null,
                Attachment = present ? new("item", [number], "sample", "application/octet-stream") : null,
            };
            data.Annotations.Add(new("Unsupported"));
            data.Annotations.Add(source);
            var result = XfdfReader.Read(XfdfWriter.Write(data)).Annotations.Single();
            return result.Subtype == source.Subtype && result.Rect == source.Rect && result.Date == source.Date && result.CreationDate == source.CreationDate
                && result.InteriorColor == source.InteriorColor && result.IsOpen == source.IsOpen && result.Page == source.Page
                && (present ? result.Attachment is { FileName: "item" } attached && attached.Data.AsSpan().SequenceEqual([number]) : result.Attachment is null);
        });
}
