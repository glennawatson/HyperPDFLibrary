// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>One line of a footnote and the paragraph it belongs to.</summary>
/// <param name="Paragraph">The paragraph.</param>
/// <param name="Line">The line.</param>
/// <param name="Height">The room the line takes, with the space after its paragraph when it is the paragraph's last.</param>
[DebuggerDisplay("NoteLine: {Height} pt")]
internal readonly record struct NoteLine(LaidOutParagraph Paragraph, LineBox Line, float Height);
