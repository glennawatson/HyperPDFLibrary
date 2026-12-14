// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Signatures;

/// <summary>
/// Finds the signatures a full rewrite would invalidate: filled signature fields and catalog permissions (DocMDP, UR3). A
/// signed document must be saved incrementally to keep its signatures valid.
/// </summary>
public static class SignaturePresence
{
    /// <summary>Determines whether a document holds a signature over its bytes.</summary>
    /// <param name="store">The document's objects.</param>
    /// <returns><see langword="true"/> when the catalog has /Perms or a signature field has a value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    public static bool HasSignature(PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var catalog = store.Catalog;
        if (catalog.ContainsKey(KnownName.Perms))
        {
            return true;
        }

        var fields = catalog.GetDictionary(KnownName.AcroForm)?.GetArray(KnownName.Fields);
        return fields is not null && HasSignedField(fields);
    }

    /// <summary>Stops a full rewrite of a signed document, whose new bytes no signature would cover.</summary>
    /// <param name="store">The document's objects.</param>
    /// <exception cref="PdfException">The document is signed.</exception>
    internal static void ThrowIfSigned(PdfObjectStore store)
    {
        if (HasSignature(store))
        {
            throw new PdfException(
                "The document is signed, and rewriting the whole file would leave signatures that no longer match its bytes. "
                + "Save incrementally to keep the signatures, or remove them with PdfDocumentSignatureEditing.RemoveSignatures first to write an unsigned copy.");
        }
    }

    /// <summary>Determines whether a field tree holds a signature field with a value.</summary>
    /// <param name="fields">The fields.</param>
    /// <returns><see langword="true"/> when one is found.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasSignedField(PdfArray fields) => HasSignedField(fields, 0, default, []);

    /// <summary>
    /// Records a visit to a field, so a looping tree is walked once. An object shared by signature and other fields is visited
    /// once for each, so the sharing cannot hide a signature.
    /// </summary>
    /// <param name="visits">The visits made so far.</param>
    /// <param name="raw">The field as its array holds it.</param>
    /// <param name="type">The effective field type.</param>
    /// <returns><see langword="true"/> for a direct field or a first visit.</returns>
    internal static bool IsFirstVisit(HashSet<FieldVisit> visits, PdfValue raw, PdfName type) =>
        !raw.IsReference || visits.Add(new(raw.AsReference().Number, type.Is(KnownName.Sig)));

    /// <summary>Gets the effective field type (ISO 32000-2 Table 226).</summary>
    /// <param name="field">The current field dictionary.</param>
    /// <param name="inheritedType">The enclosing field's type.</param>
    /// <returns>The local type if specified, otherwise the inherited type.</returns>
    internal static PdfName FieldType(PdfDictionary field, PdfName inheritedType) =>
        field.GetName(KnownName.FT) is { IsNone: false } type ? type : inheritedType;

    /// <summary>Determines whether this field supplies a signature value.</summary>
    /// <param name="field">The field.</param>
    /// <param name="type">The effective, possibly inherited, field type.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsSignedField(PdfDictionary field, PdfName type) => type.Is(KnownName.Sig) && !field.GetRaw(KnownName.V).IsNull;

    /// <summary>Walks a field tree for a signature field with a value.</summary>
    /// <param name="fields">The fields.</param>
    /// <param name="depth">The nesting depth.</param>
    /// <param name="inheritedType">The field type inherited from the enclosing field, if any.</param>
    /// <param name="visits">The visits made so far.</param>
    /// <returns><see langword="true"/> when one is found.</returns>
    private static bool HasSignedField(PdfArray fields, int depth, PdfName inheritedType, HashSet<FieldVisit> visits)
    {
        if (depth > PdfLimits.MaxNesting)
        {
            return false;
        }

        for (var i = 0; i < fields.Count; i++)
        {
            if (fields.GetDictionary(i) is not { } field)
            {
                continue;
            }

            var type = FieldType(field, inheritedType);
            if (!IsFirstVisit(visits, fields.GetRaw(i), type))
            {
                continue;
            }

            if (IsSignedField(field, type) || (field.GetArray(KnownName.Kids) is { } kids && HasSignedField(kids, depth + 1, type, visits)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One visit of a field.</summary>
    /// <param name="Number">The field's object number.</param>
    /// <param name="IsSignature">Whether it was visited as a signature field.</param>
    internal readonly record struct FieldVisit(int Number, bool IsSignature);
}
