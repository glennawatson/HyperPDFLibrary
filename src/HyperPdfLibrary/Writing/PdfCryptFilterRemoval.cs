// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Writing;

/// <summary>Drops a stream's /Crypt filter when the file being written cannot honour it.</summary>
internal static class PdfCryptFilterRemoval
{
    /// <summary>
    /// Gets the dictionary to write for a stream. A /Crypt filter is dropped when the file is not encrypted, or names a
    /// crypt filter the file does not define (ISO 32000-2, 7.4.10).
    /// </summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="security">The handler the file is encrypted with, or <see langword="null"/>.</param>
    /// <returns>The dictionary itself, or a copy without the filter.</returns>
    internal static PdfDictionary ForOutput(PdfDictionary dictionary, PdfSecurityHandler? security)
    {
        var filter = dictionary.Get(KnownName.Filter);
        var filters = filter.AsArray();
        if (!(filters?.GetName(0) ?? filter.AsName()).Is(KnownName.Crypt) || (security is not null && Defines(security, dictionary)))
        {
            return dictionary;
        }

        var copy = dictionary.Clone();
        RemoveFirst(copy, KnownName.Filter, filters);
        RemoveFirst(copy, KnownName.DecodeParms, dictionary.Get(KnownName.DecodeParms).AsArray());
        return copy;
    }

    /// <summary>Gets whether a handler can apply the crypt filter a stream names.</summary>
    /// <param name="security">The handler.</param>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <returns><see langword="true"/> for the identity filter and for a filter the handler defines.</returns>
    private static bool Defines(PdfSecurityHandler security, PdfDictionary dictionary)
    {
        var choice = StreamCrypt.Choose(dictionary, security);
        return choice.Clear || security.MethodOf(choice.Filter) != CryptMethod.None;
    }

    /// <summary>Removes the first entry of a per-filter value.</summary>
    /// <param name="dictionary">The dictionary to change.</param>
    /// <param name="key">/Filter or /DecodeParms.</param>
    /// <param name="entries">The value as an array, or <see langword="null"/> when it is a single entry.</param>
    private static void RemoveFirst(PdfDictionary dictionary, KnownName key, PdfArray? entries)
    {
        if (entries is not { Count: > 1 })
        {
            _ = dictionary.Remove(key);
            return;
        }

        var rest = entries.Clone();
        rest.RemoveAt(0);
        dictionary.Set(key, PdfValue.FromArray(rest));
    }
}
