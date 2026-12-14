// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>A PDF MAC token with one part replaced, and what checking it gives.</summary>
/// <param name="Name">The part's name.</param>
/// <param name="Replacement">The bytes used instead.</param>
/// <param name="Expected">The status.</param>
internal sealed record MacTokenCase(string Name, byte[] Replacement, PdfMacTokenStatus Expected);
