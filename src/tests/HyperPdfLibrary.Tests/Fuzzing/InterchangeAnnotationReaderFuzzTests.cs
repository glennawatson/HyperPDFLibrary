// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Interchange;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation dictionaries whose optional entries are absent, direct, or indirect.</summary>
public sealed class InterchangeAnnotationReaderFuzzTests
{
    /// <summary>A named parent takes precedence over a generated name. An unresolved reply name is not invented.</summary>
    [Test]
    public void ReplyRefersToTheParentsName() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (suffix, named, generated, group) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { NextNumberState = 1 };
            var parent = new PdfDictionary(store);
            var name = $"Parent{suffix}";
            if (named)
            {
                parent.Set(KnownName.NM, PdfValue.FromString(PdfText.Encode(name)));
            }

            var id = StoreEditing.Add(store, PdfValue.FromDictionary(parent));
            var annot = new PdfDictionary(store);
            annot.Set(KnownName.Subtype, PdfValue.FromName(store.Names.Intern("Text")));
            annot.Set(KnownName.IRT, PdfValue.FromReference(id));
            if (group)
            {
                annot.Set(KnownName.RT, PdfValue.FromName(KnownName.Group));
            }

            const string Generated = "assigned";
            var names = new Dictionary<int, string>();
            if (generated)
            {
                names[id.Number] = Generated;
            }

            var result = InterchangeAnnotationReader.Read(annot, default, 0, names)!;
            return result.InReplyTo == (named ? name : names.GetValueOrDefault(id.Number)) && result.ReplyType == (group ? "Group" : null);
        });

    /// <summary>Border styles take precedence over legacy border arrays, even when the style dictionary is empty.</summary>
    [Test]
    public void LegacyWidthIsUsedOnlyWithoutAStyleDictionary() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (width, style, entries) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var annot = new PdfDictionary(store);
            var name = $"A{width}";
            var id = new PdfObjectId(width + 1, 0);
            if (InterchangeAnnotationReader.Read(new(null), id, 0, []) is not null || InterchangeAnnotationReader.Read(annot, id, 0, []) is not null)
            {
                return false;
            }

            annot.Set(KnownName.Subtype, PdfValue.FromName(store.Names.Intern("Text")));
            var number = PdfValue.FromInteger(width);
            var zero = PdfValue.FromInteger(0);
            annot.Set(KnownName.Border, PdfValue.FromArray(new(store, [zero, zero, number])));
            annot.Set(KnownName.InkList, PdfValue.FromArray(new(store, [zero])));
            var effect = new PdfDictionary(store);
            annot.Set(KnownName.BE, PdfValue.FromDictionary(effect));
            annot.Set(KnownName.Popup, PdfValue.FromDictionary(new(store)));
            if (style)
            {
                var border = new PdfDictionary(store);
                annot.Set(KnownName.BS, PdfValue.FromDictionary(border));
                if (entries)
                {
                    border.Set(KnownName.W, number);
                    border.Set(KnownName.S, PdfValue.FromName(KnownName.D));
                    border.Set(KnownName.D, PdfValue.FromArray(new(store, [number])));
                }
            }

            var result = InterchangeAnnotationReader.Read(annot, id, 0, new() { [id.Number] = name })!;
            return result.Name == name && result.Intensity is null && result.Popup is null && result.Gestures.Span[0].IsEmpty
                && (style && !entries ? result.Width is null : result.Width.Equals((float)width)) && result.Style == (style && entries ? "D" : null)
                && (style && entries ? result.Dashes.Span.SequenceEqual([(float)width]) : result.Dashes.IsEmpty);
        });

    /// <summary>A missing embedded stream is different from an embedded file without a name or media type.</summary>
    [Test]
    public void FileSpecificationsPreferUnicodeNames() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, unicode, legacy) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var annot = new PdfDictionary(store);
            annot.Set(KnownName.Subtype, PdfValue.FromName(store.Names.Intern("FileAttachment")));
            PdfInterchangeAttachment? Read() => InterchangeAnnotationReader.Read(annot, default, 0, [])!.Attachment;
            var spec = new PdfDictionary(store);
            var embedded = new PdfDictionary(store);
            if (Read() is not null)
            {
                return false;
            }

            annot.Set(store.Names.Intern("FS"), PdfValue.FromDictionary(spec));
            if (Read() is not null)
            {
                return false;
            }

            spec.Set(KnownName.EF, PdfValue.FromDictionary(embedded));
            if (Read() is not null)
            {
                return false;
            }

            embedded.Set(KnownName.F, PdfValue.FromStream(new(new(store), bytes)));
            if (unicode)
            {
                spec.Set(KnownName.UF, PdfValue.FromString(PdfText.Encode("猫")));
            }

            if (legacy)
            {
                spec.Set(KnownName.F, PdfValue.FromString("file"u8.ToArray()));
            }

            var fallback = legacy ? "file" : string.Empty;
            return Read() is { MimeType: null, Description: null } attachment && attachment.FileName == (unicode ? "猫" : fallback)
                && bytes.AsSpan().SequenceEqual(attachment.Data);
        });
}
