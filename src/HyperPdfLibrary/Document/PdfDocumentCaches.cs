// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Document;

/// <summary>
/// Publishes values a reader computed from the document's objects into the document's caches. A reader reads the revision
/// before it computes; an edit changes the revision before it clears the caches. So a value computed from objects an edit
/// replaced is never left in a cache.
/// </summary>
internal static class PdfDocumentCaches
{
    /// <summary>Gets the revision of the document's objects, to read before computing a value to publish.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The revision.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Revision(PdfDocument document) => Volatile.Read(ref document.State.ObjectsRevision);

    /// <summary>Stores a value in a cache slot only if the objects still have the revision it was computed from.</summary>
    /// <typeparam name="T">The type of the cached value.</typeparam>
    /// <param name="document">The document.</param>
    /// <param name="slot">The cache slot.</param>
    /// <param name="value">The value.</param>
    /// <param name="revision">The revision read before the value was computed.</param>
    /// <returns>The value stored, which the caller uses whether or not it stayed in the slot.</returns>
    internal static T Publish<T>(PdfDocument document, ref T? slot, T value, int revision)
        where T : class
    {
        lock (document.Objects.Gate)
        {
            if (Revision(document) == revision)
            {
                Volatile.Write(ref slot, value);
            }
        }

        return value;
    }

    /// <summary>Keeps the first value stored at the same revision. A late reader cannot evict a newer reader's value.</summary>
    /// <typeparam name="T">The type of the cached value.</typeparam>
    /// <param name="document">The document.</param>
    /// <param name="slot">The cache slot.</param>
    /// <param name="value">The value.</param>
    /// <param name="revision">The revision read before the value was computed.</param>
    /// <returns>The first published value for the revision, or the caller's private value when the revision changed.</returns>
    internal static T PublishFirst<T>(PdfDocument document, ref T? slot, T value, int revision)
        where T : class
    {
        lock (document.Objects.Gate)
        {
            return Revision(document) == revision ? Interlocked.CompareExchange(ref slot, value, null) ?? value : value;
        }
    }

    /// <summary>Gets the array that caches a value for each page, made for the current page count.</summary>
    /// <typeparam name="T">The type of the cached value.</typeparam>
    /// <param name="document">The document.</param>
    /// <param name="slot">The cache slot.</param>
    /// <param name="revision">The revision read before the page count was.</param>
    /// <returns>The array. It is private to the caller, and not cached, when an edit ran since the revision was read.</returns>
    internal static T?[] PerPage<T>(PdfDocument document, ref T?[]? slot, int revision)
        where T : class =>
        Volatile.Read(ref slot) ?? PdfDocumentCaches.PublishFirst(document, ref slot, new T?[document.PageCount], revision);
}
