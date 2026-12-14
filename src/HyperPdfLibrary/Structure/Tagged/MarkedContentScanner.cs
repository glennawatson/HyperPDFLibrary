// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Text;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Syntax;

namespace HyperPdfLibrary.Structure.Tagged;

/// <summary>
/// Lists a page's marked content operators in the order the content interpreter runs them, following form XObjects,
/// and reads their property lists, including inline ones. The interpreter passes only named property lists to its
/// device, so <see cref="MarkedContentRecorder"/> takes the inline ones from here.
/// </summary>
internal static class MarkedContentScanner
{
    /// <summary>Gets the artifact tag.</summary>
    private static ReadOnlySpan<byte> ArtifactTag => "Artifact"u8;

    /// <summary>Lists a page's marked content operators.</summary>
    /// <param name="document">The document.</param>
    /// <param name="page">The page.</param>
    /// <param name="output">Receives the operators in running order.</param>
    /// <returns><see langword="true"/> when the page paints an image, decodable or not.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Scan(PdfDocument document, PdfPage page, List<ScannedMark> output) => Scan(document, page, output, out _);

    /// <summary>Lists a page's marked content operators and counts the images painted outside marked content that holds real content or an artifact.</summary>
    /// <param name="document">The document.</param>
    /// <param name="page">The page.</param>
    /// <param name="output">Receives the operators in running order.</param>
    /// <param name="untaggedImages">Receives the number of images painted outside marked content with an id and outside artifacts.</param>
    /// <returns><see langword="true"/> when the page paints an image, decodable or not.</returns>
    internal static bool Scan(PdfDocument document, PdfPage page, List<ScannedMark> output, out int untaggedImages)
    {
        using var content = PdfPageContentScope.Lease(document, page, CancellationToken.None);
        return Scan(document, page, content.Content, output, out untaggedImages);
    }

    /// <summary>Lists the marked content operators of a page whose content is already decoded.</summary>
    /// <param name="document">The document.</param>
    /// <param name="page">The page.</param>
    /// <param name="content">The page's decoded content.</param>
    /// <param name="output">Receives the operators in running order.</param>
    /// <param name="untaggedImages">Receives the number of images painted outside marked content with an id and outside artifacts.</param>
    /// <returns><see langword="true"/> when the page paints an image, decodable or not.</returns>
    internal static bool Scan(PdfDocument document, PdfPage page, ReadOnlySpan<byte> content, List<ScannedMark> output, out int untaggedImages)
    {
        List<PdfDictionary?> resources = [page.Resources];
        var state = new ScanState(output);
        state.Images |= ScanStream(document, content, resources, 0, state);
        untaggedImages = state.UntaggedImages;
        return state.Images;
    }

    /// <summary>Scans one content stream.</summary>
    /// <param name="document">The document.</param>
    /// <param name="content">The decoded content.</param>
    /// <param name="resources">The resource dictionaries in force, innermost last.</param>
    /// <param name="depth">The form nesting depth.</param>
    /// <param name="state">Receives the operators and tracks the open marked content.</param>
    /// <returns><see langword="true"/> when the stream paints an image.</returns>
    private static bool ScanStream(PdfDocument document, ReadOnlySpan<byte> content, List<PdfDictionary?> resources, int depth, ScanState state)
    {
        Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
        var reader = new ContentReader(content, document.Objects.Names, operands);
        var images = false;
        while (reader.Next(out var op))
        {
            switch (op)
            {
                case ContentOperator.BeginMarkedContent:
                    {
                        var mark = new ScannedMark(reader.Operand(0).Name, -1, null);
                        state.Open(mark, document.Objects.Names.NameEquals(mark.Tag, ArtifactTag));
                        break;
                    }

                case ContentOperator.BeginMarkedContentProperties:
                    {
                        var mark = ReadMark(document, content, reader.Operand(0).Name, reader.Operand(1), resources);
                        state.Open(mark, document.Objects.Names.NameEquals(mark.Tag, ArtifactTag));
                        break;
                    }

                case ContentOperator.EndMarkedContent:
                    {
                        state.Close();
                        break;
                    }

                case ContentOperator.PaintXObject:
                    {
                        images |= ScanXObject(document, reader.Operand(0).Name, resources, depth, state);
                        break;
                    }

                case ContentOperator.BeginInlineImage:
                    {
                        images = true;
                        state.CountImage();
                        break;
                    }

                default:
                    {
                        break;
                    }
            }
        }

        return images;
    }

    /// <summary>Reads a <c>BDC</c>'s property list.</summary>
    /// <param name="document">The document.</param>
    /// <param name="content">The content the operator is in.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="properties">The property list operand: a name or an inline dictionary.</param>
    /// <param name="resources">The resource dictionaries in force.</param>
    /// <returns>The mark.</returns>
    private static ScannedMark ReadMark(PdfDocument document, ReadOnlySpan<byte> content, PdfName tag, ContentOperand properties, List<PdfDictionary?> resources)
    {
        if (properties.Kind == ContentOperandKind.Name)
        {
            var named = FindResource(resources, KnownName.Properties, properties.Name).AsDictionary();
            return new(tag, Math.Max(-1, named?.GetInt32(KnownName.MCID, -1) ?? -1), named);
        }

        if (properties.Kind != ContentOperandKind.Dictionary)
        {
            return new(tag, -1, null);
        }

        var inline = content.Slice(properties.Start, properties.Length);

        // Only the single-key form can skip building a dictionary. Text in a string, comment or nested dictionary is not a top-level /MCID.
        if (!document.Objects.Names.NameEquals(tag, ArtifactTag) && TrySimpleId(inline, out var id))
        {
            return new(tag, Math.Max(-1, id), null);
        }

        var parsed = new PdfParser(inline.ToArray(), 0, document.Objects, document.Objects.Names).ParseValue().RequireDictionary();
        return new(tag, Math.Max(-1, parsed.GetInt32(KnownName.MCID, -1)), parsed);
    }

    /// <summary>Reads a dictionary containing a single integer MCID without allocating.</summary>
    /// <param name="inline">A dictionary operand starting with the opening brackets.</param>
    /// <param name="id">The parsed integer.</param>
    /// <returns>Whether the entire dictionary matched.</returns>
    private static bool TrySimpleId(ReadOnlySpan<byte> inline, out int id)
    {
        id = -1;
        var lexer = new PdfLexer(inline, "<<"u8.Length);
        return lexer.Next() == PdfTokenKind.Name && lexer.Lexeme.SequenceEqual("MCID"u8) && lexer.Next() == PdfTokenKind.Number
            && Utf8Parser.TryParse(lexer.Lexeme, out id, out var consumed) && consumed == lexer.LexemeLength && lexer.Next() == PdfTokenKind.DictionaryEnd;
    }

    /// <summary>Scans an XObject that <c>Do</c> paints, as the interpreter would run it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="name">The XObject's resource name.</param>
    /// <param name="resources">The resource dictionaries in force.</param>
    /// <param name="depth">The form nesting depth.</param>
    /// <param name="state">Receives the operators and tracks the open marked content.</param>
    /// <returns><see langword="true"/> when the XObject is an image or a form that paints one.</returns>
    private static bool ScanXObject(PdfDocument document, PdfName name, List<PdfDictionary?> resources, int depth, ScanState state)
    {
        if (depth >= PdfLimits.MaxDrawDepth || FindResource(resources, KnownName.XObject, name).AsStream() is not { } xobject)
        {
            return false;
        }

        var dictionary = xobject.Dictionary;
        var membership = dictionary.GetRaw(KnownName.OC);
        if (!membership.IsNull && !PdfDocumentLayers.GetOptionalContent(document).IsVisible(membership))
        {
            return false;
        }

        if (dictionary.IsName(KnownName.Subtype, KnownName.Form))
        {
            return ScanForm(document, xobject, resources, depth, state);
        }

        var isImage = dictionary.IsName(KnownName.Subtype, KnownName.Image);
        if (isImage)
        {
            state.CountImage();
        }

        return isImage;
    }

    /// <summary>Scans a form XObject's content with its own resources.</summary>
    /// <param name="document">The document.</param>
    /// <param name="form">The form.</param>
    /// <param name="resources">The resource dictionaries in force.</param>
    /// <param name="depth">The form nesting depth.</param>
    /// <param name="state">Receives the operators and tracks the open marked content.</param>
    /// <returns><see langword="true"/> when the form paints an image.</returns>
    private static bool ScanForm(PdfDocument document, PdfStream form, List<PdfDictionary?> resources, int depth, ScanState state)
    {
        if (!state.Nesting.TryEnter(form))
        {
            return false;
        }

        var content = default(PooledBuffer);
        resources.Add(form.Dictionary.GetDictionary(KnownName.Resources) ?? resources[^1]);
        try
        {
            _ = form.Decode(ref content);
            return ScanStream(document, content.WrittenSpan, resources, depth + 1, state);
        }
        finally
        {
            state.Nesting.Leave();
            resources.RemoveAt(resources.Count - 1);
            content.Dispose();
        }
    }

    /// <summary>Finds a named resource, innermost resources first.</summary>
    /// <param name="resources">The resource dictionaries in force.</param>
    /// <param name="category">The resource category.</param>
    /// <param name="name">The resource name.</param>
    /// <returns>The resource; null when missing.</returns>
    private static PdfValue FindResource(List<PdfDictionary?> resources, KnownName category, PdfName name)
    {
        for (var i = resources.Count - 1; i >= 0; i--)
        {
            var value = resources[i]?.GetDictionary(category)?.Get(name) ?? default;
            if (!value.IsNull)
            {
                return value;
            }
        }

        return default;
    }
}
