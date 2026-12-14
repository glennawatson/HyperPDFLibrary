// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inline, named and malformed marked-content properties and the scope of each mark.</summary>
public sealed class PageContentParseMarksFuzzTests
{
    /// <summary>Only a resolved property dictionary supplies a marked content ID. The following object starts outside the sequence.</summary>
    [Test]
    public void MarkedContentPreservesItsPropertyOperand() =>
        Gen.Byte.Sample(static id =>
        {
            var inline = string.Create(CultureInfo.InvariantCulture, $"<< /MCID {id} >>");
            foreach (var operand in new[] { inline, "/Absent", "1" })
            {
                var commands = $"/Span {operand} BDC 0 0 1 1 re f EMC 0 0 1 1 re f";
                using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(commands), null);
                var objects = PdfPageContentReader.Read(doc, 0).Objects;
                var mark = objects[0].Marks.Single();
                if (mark.MarkedContentId != (operand == inline ? id : PdfMark.NoMarkedContentId)
                    || mark.PropertiesName.IsNone == (operand == "/Absent") || objects[1].Marks.Count != 0)
                {
                    return false;
                }
            }

            return true;
        });
}
