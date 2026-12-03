// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>An endnote whose number is in the text, waiting for an endnote list to show it.</summary>
/// <param name="Note">The note.</param>
/// <param name="Label">The note's number as written.</param>
/// <param name="ReferenceName">The destination of the number in the text, which the note links back to.</param>
/// <param name="NoteName">The destination of the note, which the number in the text links to.</param>
[DebuggerDisplay("PendingEndnote: {Label}")]
internal sealed record PendingEndnote(PdfEndnote Note, string Label, string ReferenceName, string NoteName);
