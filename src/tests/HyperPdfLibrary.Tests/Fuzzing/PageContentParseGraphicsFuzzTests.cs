// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that nested clip bounds are intersected, not replaced by the last path.</summary>
public sealed class PageContentParseGraphicsFuzzTests
{
    /// <summary>Both clipping paths stay on the object and agree on their intersection.</summary>
    [Test]
    public void NestedClipsKeepOnlyTheOverlap() =>
        Gen.Byte.Sample(static offset =>
        {
            const int width = 4;
            var commands = string.Create(CultureInfo.InvariantCulture, $"{offset} 0 {width} 1 re W n {offset + 1} 0 {width} 1 re W* n 0 0 1 1 re f");
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(commands), null);
            var obj = PdfPageContentReader.Read(doc, 0).Objects.Single();
            return obj.ClipPaths.Count == 1 + 1 && obj.ClipBounds == new PdfRectangle(offset + 1, 0, offset + width, 1);
        });
}
