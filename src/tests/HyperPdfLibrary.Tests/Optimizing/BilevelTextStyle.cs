// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Optimizing;

/// <summary>How <see cref="BilevelTestPages"/> draws a text page.</summary>
/// <param name="Scale">The pixels per glyph pixel.</param>
/// <param name="Seed">The random seed.</param>
/// <param name="StrayPixels">The number of stray black pixels added.</param>
internal readonly record struct BilevelTextStyle(int Scale, int Seed, int StrayPixels);
