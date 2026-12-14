// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Objects;

/// <summary>Checks that something the code relies on is present, and reports a damaged document when it is not.</summary>
internal static class Required
{
    /// <summary>Gets a value that has to be present.</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The value, never <see langword="null"/>.</returns>
    /// <exception cref="PdfException">The value is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T Value<T>(T? value)
        where T : class => value ?? throw Missing(typeof(T));

    /// <summary>Gets a number or small value that has to be present.</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The value it holds.</returns>
    /// <exception cref="PdfException">The value is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T Value<T>(T? value)
        where T : struct => value.HasValue ? value.GetValueOrDefault() : throw Missing(typeof(T));

    /// <summary>Makes the error for something missing.</summary>
    /// <param name="type">The missing type.</param>
    /// <returns>The error.</returns>
    private static PdfException Missing(Type type) => new($"The document has no {type.Name} where one is needed.");
}
