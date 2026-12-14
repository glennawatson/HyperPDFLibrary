// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Writing;

/// <summary>
/// Finds a number for an object a save makes that no reference in the document names. A damaged file may refer to objects
/// it does not have; taking such a number would give that reference a meaning it never had.
/// </summary>
internal static class UnreferencedNumber
{
    /// <summary>Finds the first number past the document's objects that nothing refers to.</summary>
    /// <param name="store">The document's objects.</param>
    /// <returns>The number.</returns>
    internal static int FindPastEnd(PdfObjectStore store)
    {
        var named = new HashSet<int>();
        Collect(PdfValue.FromDictionary(store.Trailer), store.Size, 0, named);
        for (var number = 1; number < store.Size; number++)
        {
            PdfOpenContext.ThrowIfCancelled(store.Context);
            Collect(StoreReading.GetObject(store, new(number, 0)), store.Size, 0, named);
        }

        var free = store.Size;
        while (named.Contains(free))
        {
            free++;
        }

        return free;
    }

    /// <summary>Adds the numbers from a limit up that a value refers to.</summary>
    /// <param name="value">The value.</param>
    /// <param name="from">The first number of interest.</param>
    /// <param name="depth">The nesting depth.</param>
    /// <param name="named">The numbers referred to.</param>
    private static void Collect(PdfValue value, int from, int depth, HashSet<int> named)
    {
        if (value.IsReference)
        {
            if (value.AsReference().Number >= from)
            {
                _ = named.Add(value.AsReference().Number);
            }

            return;
        }

        // The writer refuses values nested deeper than this, so nothing below is written.
        if (depth > PdfLimits.MaxNesting)
        {
            return;
        }

        if (value.Kind == PdfKind.Array)
        {
            foreach (var item in value.RequireArray().Items)
            {
                Collect(item, from, depth + 1, named);
            }
        }
        else if (value.Kind is PdfKind.Dictionary or PdfKind.Stream)
        {
            var dictionary = value.RequireDictionary();
            for (var i = 0; i < dictionary.Count; i++)
            {
                Collect(dictionary.GetValueAt(i), from, depth + 1, named);
            }
        }
    }
}
