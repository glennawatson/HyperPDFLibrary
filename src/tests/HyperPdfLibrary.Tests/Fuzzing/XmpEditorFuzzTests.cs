// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks byte-preserving XMP edits across encodings, container shapes and quoted attributes.</summary>
public sealed class XmpEditorFuzzTests
{
    /// <summary>The number of generated packets per property.</summary>
    private const int Samples = 48;

    /// <summary>A language edit changes the requested translations without rewriting unrelated packet bytes.</summary>
    [Test]
    public void LanguageAndScalarEditsPreserveUnrelatedMetadata() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<XmpEncoding>())),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(
            static (format, mark, hasDefault, suffix) =>
            {
                using var budget = FuzzInputs.Budget();
                const string keep = "<other:private xmlns:other='urn:private'>keep; É</other:private>";
                var initial = hasDefault ? "<r:li xml:lang='x-default'>old</r:li>" : string.Empty;
                var xml = $"""
                    <r:RDF xmlns:r="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><r:Description xmlns:d="http://purl.org/dc/elements/1.1/" xmlns:p="http://ns.adobe.com/pdf/1.3/" p:Keywords = 'before'>
                    <d:title><r:Alt>{initial}<r:li xml:lang="fr">ancien</r:li><r:li xml:lang="de">bleibt</r:li></r:Alt></d:title>
                    {keep}</r:Description></r:RDF>
                    """;
                var encoding = EncodingFor(format, mark);
                byte[] packet = [.. encoding.GetPreamble(), .. encoding.GetBytes(xml)];
                var title = string.Create(CultureInfo.InvariantCulture, $"A&B <'{suffix}'>");
                XmpChange[] changes = [new(XmpProperty.Title, title, "fr"), new(XmpProperty.Author, title), new(XmpProperty.Keywords, title), new(XmpProperty.Creator, title)];
                var written = XmpEditor.Apply(packet, changes);
                if (written is null || !written.AsSpan().StartsWith(encoding.GetPreamble()) || !encoding.GetString(written).Contains(keep, StringComparison.Ordinal))
                {
                    return false;
                }

                var parsed = XmpParser.Parse(written, budget.Token);
                var cleared = XmpEditor.Apply(written, [new(XmpProperty.Author, string.Empty), new(XmpProperty.Keywords, string.Empty)]);
                if (cleared is null || parsed.Title != title || parsed.Keywords != title || parsed.CreatorTool != title || !parsed.Creators.AsSpan().SequenceEqual([title]))
                {
                    return false;
                }

                var after = XmpParser.Parse(cleared, budget.Token);
                return after.Title == title && after.Creators.Length == 0 && after.Keywords is null && encoding.GetString(cleared).Contains("bleibt", StringComparison.Ordinal)
                    && XmpEditor.TryApply(written, changes, out var same) && same is null;
            },
            iter: Samples);

    /// <summary>An empty description still accepts properties. Invalid XML is not rewritten.</summary>
    [Test]
    public void EmptyDescriptionsAndInvalidPacketsAreDistinct() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (closed, value) =>
        {
            using var budget = FuzzInputs.Budget();
            var description = closed ? "<r:Description/>" : "<r:Description></r:Description>";
            var source = Encoding.UTF8.GetBytes($"<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>{description}</r:RDF>");
            var creator = value.ToString(CultureInfo.InvariantCulture);
            XmpChange[] changes = [new(XmpProperty.Creator, creator)];
            var first = XmpEditor.Apply(source, changes);
            return first is not null && XmpParser.Parse(first, budget.Token).CreatorTool == creator
                && !XmpEditor.TryApply([], changes, out _) && !XmpEditor.TryApply("<d>"u8, changes, out _)
                && XmpEditor.Apply("<x/>"u8, changes) is null;
        });

    /// <summary>Gets the independent encoder used to construct and read test packets.</summary>
    /// <param name="format">The XML encoding.</param>
    /// <param name="mark">Whether it writes a byte order mark.</param>
    /// <returns>The encoder.</returns>
    private static Encoding EncodingFor(XmpEncoding format, bool mark) => format switch
    {
        XmpEncoding.Utf16LittleEndian => new UnicodeEncoding(false, mark),
        XmpEncoding.Utf16BigEndian => new UnicodeEncoding(true, mark),
        XmpEncoding.Utf32LittleEndian => new UTF32Encoding(false, mark),
        XmpEncoding.Utf32BigEndian => new UTF32Encoding(true, mark),
        _ => new UTF8Encoding(mark),
    };
}
