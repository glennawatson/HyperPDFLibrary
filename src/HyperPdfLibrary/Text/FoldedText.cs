// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Text;

/// <summary>Page text folded for searching.</summary>
/// <param name="Text">The folded text.</param>
/// <param name="Map">
/// The page text index of each folded character, or <see langword="null"/> when each folded character came from the source
/// character at its own index. A source character that decomposed gives several entries with its index.
/// </param>
/// <param name="SourceLength">The length of the page text the folded text came from.</param>
/// <param name="Order">Positions in <paramref name="Map"/> before combining marks were reordered, or null when none moved.</param>
[DebuggerDisplay("FoldedText: {Text.Length} chars")]
internal sealed record FoldedText(string Text, int[]? Map, int SourceLength, int[]? Order)
{
    /// <summary>Initializes a new instance of the <see cref="FoldedText"/> class for text that kept its length.</summary>
    /// <param name="text">The folded text.</param>
    /// <param name="map">The page text index of each folded character, or <see langword="null"/>.</param>
    internal FoldedText(string text, int[]? map)
        : this(text, map, text.Length, null)
    {
    }

    /// <summary>Gets the folded characters and their source positions for searching.</summary>
    internal FoldedView View => new(Text, Map, SourceLength, Order);
}
