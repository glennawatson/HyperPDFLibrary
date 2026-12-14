// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks stable subset names and renaming of fonts with direct and indirect child objects.</summary>
public sealed class FontNamingFuzzTests
{
    /// <summary>The tag placed on the expected subset.</summary>
    private const string NewTag = "SUBSET";

    /// <summary>The PDF font subset tag depends on the glyph set, not traversal order or duplicate insertions.</summary>
    [Test]
    public void TagIgnoresInsertionOrder() =>
        Gen.Select(Gen.Int, Gen.Byte.Array, Gen.Bool).Sample(static (program, bytes, overflow) =>
        {
            using var first = new CodeBitSet();
            using var second = new CodeBitSet(true);
            foreach (var value in bytes)
            {
                _ = first.Add(value);
            }

            if (overflow)
            {
                _ = first.Add(CodeBitSet.BitLimit);
                _ = first.Add(-1);
                _ = second.Add(-1);
                _ = second.Add(CodeBitSet.BitLimit);
            }

            foreach (var value in bytes.Reverse())
            {
                _ = second.Add(value);
            }

            var tag = FontNaming.Tag(program, first);
            return tag.Length == FontNaming.TagLength && tag.All(static c => c is >= 'A' and <= 'Z')
                && CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(tag.AsSpan()), MemoryMarshal.AsBytes(FontNaming.Tag(program, second).AsSpan()));
        });

    /// <summary>A valid old tag is replaced; an invalid prefix is part of the font's name and is kept.</summary>
    [Test]
    public void OnlySixCapitalsAndASeparatorAreReplaced() =>
        Gen.Select(Gen.OneOf("ABCDEF+", "ABCD!F+", "ABCDeF+", "ABCDEF-", string.Empty), Gen.Char['A', 'Z']).Sample(static (prefix, suffix) =>
        {
            var table = new PdfNameTable();
            var name = $"{prefix}Face{suffix}";
            var bare = prefix == "ABCDEF+" ? $"Face{suffix}" : name;
            var original = table.Intern(name);
            var replacement = table.Intern(FontNaming.WithTag(table.GetSpelling(original), NewTag));
            return FontNaming.BareName(table, default).Length == 0 && FontNaming.BareName(table, original) == bare
                && table.GetString(replacement) == $"{NewTag}+{bare}" && FontNaming.BareName(table, replacement) == bare;
        });

    /// <summary>Renaming copies direct descendants and descriptors, preserving external references and the input dictionary.</summary>
    [Test]
    public void AppliesOnlyToInlineFontObjects() =>
        Gen.Select(Gen.Enum<FontRenameKind>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (kind, inline, indirectChild, named) =>
        {
            var names = new PdfNameTable();
            var bare = names.Intern("Face"u8);
            var tagged = names.Intern($"{NewTag}+Face");
            var external = PdfValue.FromReference(new(1, 0));
            var original = new PdfDictionary(null);
            var descriptor = new PdfDictionary(null);
            var descendant = new PdfDictionary(null);
            if (named)
            {
                original.Set(KnownName.FontName, PdfValue.FromName(bare));
                original.Set(KnownName.BaseFont, PdfValue.FromName(bare));
                descriptor.Set(KnownName.FontName, PdfValue.FromName(bare));
                descendant.Set(KnownName.BaseFont, PdfValue.FromName(bare));
            }

            var descriptorValue = inline ? PdfValue.FromDictionary(descriptor) : external;
            original.Set(KnownName.FontDescriptor, descriptorValue);
            descendant.Set(KnownName.FontDescriptor, descriptorValue);
            var child = inline ? PdfValue.FromDictionary(descendant) : PdfValue.Null;
            var children = new PdfArray(null, [indirectChild ? external : child]);
            var descendants = !inline && indirectChild ? external : PdfValue.FromArray(children);
            original.Set(KnownName.DescendantFonts, descendants);
            var copy = FontNaming.Apply(original, new(kind, NewTag), names);
            var rootKey = kind == FontRenameKind.Descriptor ? KnownName.FontName : KnownName.BaseFont;
            if (original.GetName(rootKey) != (named ? bare : default) || copy.GetName(rootKey) != (named ? tagged : default))
            {
                return false;
            }

            var desc = copy.GetRaw(KnownName.FontDescriptor);
            if (kind == FontRenameKind.Descriptor || !inline)
            {
                if (desc != descriptorValue)
                {
                    return false;
                }
            }
            else if (desc.AsDictionary()!.GetName(KnownName.FontName) != (named ? tagged : default) || desc == descriptorValue)
            {
                return false;
            }

            if (kind != FontRenameKind.Font || !inline || indirectChild)
            {
                return copy.GetRaw(KnownName.DescendantFonts) == descendants;
            }

            var font = copy.GetArray(KnownName.DescendantFonts)!.GetDictionary(0)!;
            return !ReferenceEquals(font, descendant) && font.GetName(KnownName.BaseFont) == (named ? tagged : default)
                && font.GetDictionary(KnownName.FontDescriptor)!.GetName(KnownName.FontName) == (named ? tagged : default);
        });
}
