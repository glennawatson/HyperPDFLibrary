// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>What a caption paragraph records when it is placed: its kind, label, number, text and destination.</summary>
/// <param name="Kind">The kind, such as Figure.</param>
/// <param name="Label">The kind and number, such as Figure 2.</param>
/// <param name="Number">The number alone, as written.</param>
/// <param name="Text">The caption's text after its number.</param>
/// <param name="Destination">The named destination the caption's place gets.</param>
[DebuggerDisplay("CaptionInfo: {Label}")]
internal sealed record CaptionInfo(string Kind, string Label, string Number, string Text, string Destination);
