// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;
using HyperPdfLibrary.Writing;
using ByteArrayComparer = HyperPdfLibrary.Objects.ByteArrayComparer;

namespace HyperPdfLibrary.Editing;

/// <summary>
/// Works out how the source form's defaults meet the target's. A source font resource whose name the target uses for
/// another font gets a new name, which the carried fields' default appearance strings (<c>/DA</c>) follow. A default
/// appearance or quadding (<c>/Q</c>) that differs from the target's becomes explicit on each carried root field, so no
/// existing field changes and no carried field changes look.
/// </summary>
[DebuggerDisplay("PdfFormDefaults: {Renames.Count} renamed fonts")]
internal sealed class PdfFormDefaults
{
    /// <summary>The first byte of a name token.</summary>
    private const byte NameStart = (byte)'/';

    /// <summary>Initializes a new instance of the <see cref="PdfFormDefaults"/> class.</summary>
    /// <param name="context">The context.</param>
    internal PdfFormDefaults(PdfCarryContext context)
    {
        SourceForm = context.Source.Catalog.GetDictionary(KnownName.AcroForm);
        var targetForm = context.Catalog.GetDictionary(KnownName.AcroForm);
        HasTargetForm = targetForm is not null;
        Renames = FindRenames(context, SourceForm, targetForm);
        var sourceAppearance = RenameFonts(GetAppearance(SourceForm));
        Appearance = Differs(sourceAppearance, GetAppearance(targetForm)) ? sourceAppearance : null;
        Quadding = FindQuadding(SourceForm, targetForm);
    }

    /// <summary>Gets the source AcroForm, or <see langword="null"/>.</summary>
    internal PdfDictionary? SourceForm { get; }

    /// <summary>Gets a value indicating whether the target already has an AcroForm.</summary>
    internal bool HasTargetForm { get; }

    /// <summary>Gets the new spelling of each source font resource name that clashed, by source spelling.</summary>
    internal Dictionary<byte[], byte[]> Renames { get; }

    /// <summary>Gets the default appearance carried root fields need, or <see langword="null"/> when they inherit the target's.</summary>
    internal byte[]? Appearance { get; }

    /// <summary>Gets the quadding carried root fields need, or <see langword="null"/> when they inherit the target's.</summary>
    internal int? Quadding { get; }

    /// <summary>Follows the font renames in a default appearance string.</summary>
    /// <param name="appearance">The string's bytes.</param>
    /// <returns>A copy of the bytes with the renamed fonts.</returns>
    internal byte[] RenameFonts(ReadOnlySpan<byte> appearance)
    {
        if (Renames.Count == 0 || !appearance.Contains(NameStart))
        {
            return appearance.ToArray();
        }

        var lookup = Renames.GetAlternateLookup<ReadOnlySpan<byte>>();
        var output = default(PooledBuffer);
        var lexer = new PdfLexer(appearance);
        var start = 0;
        try
        {
            for (var kind = lexer.Next(); kind != PdfTokenKind.EndOfData; kind = lexer.Next())
            {
                if (kind != PdfTokenKind.Name || !IsFontOperand(lexer))
                {
                    continue;
                }

                var slash = lexer.LexemeStart - 1;
                if (!lookup.TryGetValue(DefaultAppearance.DecodeName(appearance[slash..lexer.Position]), out var replacement))
                {
                    continue;
                }

                output.Write(appearance[start..slash]);
                PdfSyntax.WriteName(ref output, replacement);
                start = lexer.Position;
            }

            output.Write(appearance[start..]);
            return output.ToArray();
        }
        finally
        {
            output.Dispose();
        }
    }

    /// <summary>Gets a form's default appearance string.</summary>
    /// <param name="form">The AcroForm, or <see langword="null"/>.</param>
    /// <returns>The bytes; empty when there are none.</returns>
    private static ReadOnlySpan<byte> GetAppearance(PdfDictionary? form) => form is null ? [] : form.GetStringBytes(KnownName.DA);

    /// <summary>Determines whether the source has a default appearance the target's form does not give.</summary>
    /// <param name="source">The source's default appearance, with fonts renamed.</param>
    /// <param name="target">The target's default appearance.</param>
    /// <returns><see langword="true"/> when the source has one and the target's differs.</returns>
    private static bool Differs(byte[] source, ReadOnlySpan<byte> target) => source.Length > 0 && !target.SequenceEqual(source);

    /// <summary>Gets the quadding carried root fields need.</summary>
    /// <param name="source">The source AcroForm, or <see langword="null"/>.</param>
    /// <param name="target">The target AcroForm, or <see langword="null"/>.</param>
    /// <returns>The source's quadding when it differs from the target's, otherwise <see langword="null"/>.</returns>
    private static int? FindQuadding(PdfDictionary? source, PdfDictionary? target)
    {
        var quadding = source?.GetInt32(KnownName.Q) ?? 0;
        return quadding == (target?.GetInt32(KnownName.Q) ?? 0) ? null : quadding;
    }

    /// <summary>Checks the tokens after a name without consuming them in the caller's lexer.</summary>
    /// <param name="lexer">A copy of the lexer positioned after the name.</param>
    /// <returns>Whether the name selects a font for the text font operator.</returns>
    private static bool IsFontOperand(PdfLexer lexer) =>
        lexer.Next() == PdfTokenKind.Number && lexer.Next() == PdfTokenKind.Keyword && lexer.Lexeme.SequenceEqual("Tf"u8);

    /// <summary>Determines whether two font dictionaries describe the same font.</summary>
    /// <param name="a">The first font.</param>
    /// <param name="namesA">The first font's name table.</param>
    /// <param name="b">The second font.</param>
    /// <param name="namesB">The second font's name table.</param>
    /// <returns><see langword="true"/> when their type and base font agree.</returns>
    private static bool SameFont(
        PdfDictionary a,
        PdfNameTable namesA,
        PdfDictionary b,
        PdfNameTable namesB) =>
        namesA.GetSpelling(a.GetName(KnownName.Subtype)).SequenceEqual(namesB.GetSpelling(b.GetName(KnownName.Subtype)))
        && namesA.GetSpelling(a.GetName(KnownName.BaseFont)).SequenceEqual(namesB.GetSpelling(b.GetName(KnownName.BaseFont)))
        && namesA.GetSpelling(a.GetName(KnownName.Encoding)).SequenceEqual(namesB.GetSpelling(b.GetName(KnownName.Encoding)));

    /// <summary>Determines whether a source font resource and a target font resource are the same font.</summary>
    /// <param name="context">The context.</param>
    /// <param name="sourceRaw">The source resource as stored.</param>
    /// <param name="targetFonts">The target font resources.</param>
    /// <param name="name">The name in the target.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    private static bool IsSameResource(PdfCarryContext context, PdfValue sourceRaw, PdfDictionary targetFonts, PdfName name)
    {
        var targetRaw = targetFonts.GetRaw(name);
        if (ReferenceEquals(context.Source, context.TargetStore) && sourceRaw.IsReference && sourceRaw.AsReference() == targetRaw.AsReference())
        {
            return true;
        }

        return StoreReading.Resolve(context.Source, sourceRaw).AsDictionary() is { } a
            && targetFonts.Get(name).AsDictionary() is { } b
            && SameFont(a, context.Source.Names, b, context.Sink.TargetNames);
    }

    /// <summary>Gets the font resources of a form's default resources.</summary>
    /// <param name="form">The AcroForm, or <see langword="null"/>.</param>
    /// <returns>The font resources, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PdfDictionary? GetFonts(PdfDictionary? form) => form?.GetDictionary(KnownName.DR)?.GetDictionary(KnownName.Font);

    /// <summary>Determines whether a source font resource has the name of a different font in the target.</summary>
    /// <param name="context">The context.</param>
    /// <param name="sourceRaw">The source resource as stored.</param>
    /// <param name="targetFonts">The target font resources.</param>
    /// <param name="name">The name in the target.</param>
    /// <returns><see langword="true"/> when the target uses the name for another font.</returns>
    private static bool IsClash(
        PdfCarryContext context,
        PdfValue sourceRaw,
        PdfDictionary targetFonts,
        PdfName name) =>
        targetFonts.ContainsKey(name)
        && !IsSameResource(
        context,
        sourceRaw,
        targetFonts,
        name);

    /// <summary>Picks a font resource name that neither the source nor the target uses.</summary>
    /// <param name="spelling">The clashing name.</param>
    /// <param name="used">Original and newly assigned font resource names.</param>
    /// <returns>The new spelling.</returns>
    private static byte[] FreeName(byte[] spelling, HashSet<byte[]> used)
    {
        var number = 1;
        var candidate = PdfCarryText.WithSuffix(spelling, number);
        while (!used.Add(candidate))
        {
            number++;
            candidate = PdfCarryText.WithSuffix(spelling, number);
        }

        return candidate;
    }

    /// <summary>Finds the source font resource names that the target uses for other fonts.</summary>
    /// <param name="context">The context.</param>
    /// <param name="sourceForm">The source's form defaults.</param>
    /// <param name="targetForm">The target's AcroForm, or <see langword="null"/>.</param>
    /// <returns>The new spelling of each, by source spelling.</returns>
    private static Dictionary<byte[], byte[]> FindRenames(PdfCarryContext context, PdfDictionary? sourceForm, PdfDictionary? targetForm)
    {
        var renames = new Dictionary<byte[], byte[]>(ByteArrayComparer.Instance);
        var sourceFonts = GetFonts(sourceForm);
        var targetFonts = GetFonts(targetForm);
        if (sourceFonts is null || targetFonts is null)
        {
            return renames;
        }

        var used = new HashSet<byte[]>(ByteArrayComparer.Instance);
        AddNames(used, sourceFonts, context.Source.Names);
        AddNames(used, targetFonts, context.Sink.TargetNames);
        for (var i = 0; i < sourceFonts.Count; i++)
        {
            var spelling = context.Source.Names.GetSpelling(sourceFonts.GetKeyAt(i)).ToArray();
            if (IsClash(context, sourceFonts.GetValueAt(i), targetFonts, context.Sink.TargetNames.Intern(spelling)))
            {
                renames[spelling] = FreeName(spelling, used);
            }
        }

        return renames;
    }

    /// <summary>Reserves every existing font name, regardless of its document's name table.</summary>
    /// <param name="used">The reserved spellings.</param>
    /// <param name="fonts">The font resources.</param>
    /// <param name="names">Their name table.</param>
    private static void AddNames(HashSet<byte[]> used, PdfDictionary fonts, PdfNameTable names)
    {
        for (var i = 0; i < fonts.Count; i++)
        {
            _ = used.Add(names.GetSpelling(fonts.GetKeyAt(i)).ToArray());
        }
    }
}
