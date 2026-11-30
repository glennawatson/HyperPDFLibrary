// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace HyperPdf.Core.Signatures;

/// <summary>Supplies English text for the viewer signature compatibility fixtures.</summary>
internal static class UiText
{
    /// <summary>Returns the source-language message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The English message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Get(string message) => message;

    /// <summary>Formats the source-language message.</summary>
    /// <param name="message">The format string.</param>
    /// <param name="arguments">The values to insert.</param>
    /// <returns>The formatted message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Format(string message, params object[] arguments) => string.Format(CultureInfo.InvariantCulture, message, arguments);
}
