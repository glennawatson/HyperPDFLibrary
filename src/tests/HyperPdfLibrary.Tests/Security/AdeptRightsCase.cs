// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Security;

/// <summary>A change to a signed licence and the reason reading it gives.</summary>
/// <param name="Error">Part of the error, or <see langword="null"/> when the licence is read.</param>
/// <param name="Token">Changes the token before it is signed.</param>
/// <param name="Rights">Changes the whole document after the token is signed.</param>
internal sealed record AdeptRightsCase(string? Error, Func<string, string> Token, Func<string, string> Rights)
{
    /// <summary>Makes a case that changes the token before it is signed.</summary>
    /// <param name="error">Part of the error, or <see langword="null"/>.</param>
    /// <param name="find">The text to replace.</param>
    /// <param name="replacement">The text to use.</param>
    /// <returns>The case.</returns>
    internal static AdeptRightsCase Signed(string? error, string find, string replacement) =>
        new(error, text => text.Replace(find, replacement, StringComparison.Ordinal), static text => text);

    /// <summary>Makes a case that changes the document after the token is signed.</summary>
    /// <param name="error">Part of the error, or <see langword="null"/>.</param>
    /// <param name="find">The text to replace.</param>
    /// <param name="replacement">The text to use.</param>
    /// <returns>The case.</returns>
    internal static AdeptRightsCase Changed(string? error, string find, string replacement) =>
        new(error, static text => text, text => text.Replace(find, replacement, StringComparison.Ordinal));
}
