// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Creation;

/// <summary>A header or footer drawn on a page as a form that is written when the document is finished.</summary>
/// <param name="Form">The form object the page already paints.</param>
/// <param name="Band">The band.</param>
/// <param name="Options">The flow's options, for fonts, colours, page size and margins.</param>
/// <param name="IsHeader">Whether the band is a header; otherwise a footer.</param>
/// <param name="DocumentPage">The page's number in the document, from 1.</param>
/// <param name="SectionPage">The page's index within its flow, from 0.</param>
/// <param name="Section">The flow the page belongs to.</param>
[DebuggerDisplay("PageBandJob: page {DocumentPage}, header {IsHeader}")]
internal readonly record struct PageBandJob(
    PdfObjectId Form,
    PdfPageBand Band,
    PdfFlowOptions Options,
    bool IsHeader,
    int DocumentPage,
    int SectionPage,
    FlowSection Section);
