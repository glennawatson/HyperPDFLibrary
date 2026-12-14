// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>A generated composition, the document it is composed into and how.</summary>
/// <param name="Creator">The document the fonts and images belong to.</param>
/// <param name="Composition">The content and styles.</param>
/// <param name="Options">The compose options.</param>
internal sealed record RandomCompositionCase(PdfDocumentCreator Creator, PdfComposition Composition, PdfComposeOptions Options);
