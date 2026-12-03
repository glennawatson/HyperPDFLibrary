// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A page of another document copied once as a vector form XObject, made by <see cref="PdfDocumentCreator.ImportPageAsForm(HyperPdfLibrary.Document.PdfDocument, int)"/>.
/// Draw it on any number of pages with <see cref="PdfPageCanvas.DrawForm"/> or use it as composition stationery; it is stored once
/// however often it is drawn.
/// </summary>
/// <param name="Form">The form XObject.</param>
/// <param name="Width">The width of the page as it is shown, after its crop box and rotation, in points.</param>
/// <param name="Height">The height of the page as it is shown, after its crop box and rotation, in points.</param>
[DebuggerDisplay("PdfImportedPage: {Form}, {Width} x {Height}")]
public sealed record PdfImportedPage(PdfObjectId Form, float Width, float Height);
