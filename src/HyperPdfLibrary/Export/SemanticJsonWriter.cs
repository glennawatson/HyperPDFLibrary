// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Writes a page's reading structure as JSON, version 1: each node's role, origin, text and table position, and only the
/// facts the structure has, so nothing missing is filled in.
/// </summary>
internal static class SemanticJsonWriter
{
    /// <summary>The version of the JSON model.</summary>
    internal const int Version = 1;

    /// <summary>Writes a page as a JSON object.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    internal static void WritePage(Utf8JsonWriter writer, PdfSemanticPage page, SemanticContext options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("index"u8, page.PageIndex);
        writer.WriteString("origin"u8, Name(page.Origin.ToString()));
        if (options.IncludePageAnchors)
        {
            writer.WriteString("anchor"u8, $"page-{page.PageIndex + 1}");
        }

        writer.WriteBoolean("needsTextRecognition"u8, page.NeedsTextRecognition);
        writer.WriteStartArray("nodes"u8);
        foreach (var node in page.Nodes)
        {
            if (!options.Skips(node))
            {
                WriteNode(writer, node, options);
            }
        }

        writer.WriteEndArray();
        if (options.IncludeArtifacts)
        {
            writer.WriteStartArray("artifacts"u8);
            foreach (var artifact in SemanticArtifact.Read(page))
            {
                writer.WriteStartObject();
                writer.WriteString("text"u8, artifact.Text);
                WriteBounds(writer, artifact.Bounds, options);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Makes an enum member's name camel case.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The camel-case name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Name(string name) => string.Concat(char.ToLowerInvariant(name[0]).ToString(), name[1..]);

    /// <summary>Writes a node and its children.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    private static void WriteNode(Utf8JsonWriter writer, PdfSemanticNode node, SemanticContext options)
    {
        writer.WriteStartObject();
        writer.WriteString("role"u8, Name(node.Role.ToString()));
        writer.WriteString("origin"u8, Name(node.Origin.ToString()));
        WriteFacts(writer, node);
        WriteTablePosition(writer, node);
        WriteBounds(writer, node.Bounds, options);

        if (node.Children.Count > 0)
        {
            writer.WriteStartArray("children"u8);
            foreach (var child in node.Children)
            {
                WriteNode(writer, child, options);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes bounds as <c>[left, top, right, bottom]</c> in points from the page's top left, when asked for and known.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bounds">The bounds.</param>
    /// <param name="options">The options.</param>
    private static void WriteBounds(Utf8JsonWriter writer, PdfViewerRect bounds, SemanticContext options)
    {
        if (!options.IncludeGeometry || bounds == default)
        {
            return;
        }

        writer.WriteStartArray("bounds"u8);
        writer.WriteNumberValue(bounds.Left);
        writer.WriteNumberValue(bounds.Top);
        writer.WriteNumberValue(bounds.Right);
        writer.WriteNumberValue(bounds.Bottom);
        writer.WriteEndArray();
    }

    /// <summary>Writes the facts a node has: its text, level, descriptions, language, link and list numbering.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    private static void WriteFacts(Utf8JsonWriter writer, PdfSemanticNode node)
    {
        if (node.Text is { Length: > 0 } text)
        {
            writer.WriteString("text"u8, text);
        }

        WriteOptional(writer, "actualText"u8, node.ActualText);
        WriteOptional(writer, "alternateText"u8, node.Element?.AlternateText);
        WriteOptional(writer, "inferredAlternateText"u8, node.InferredAlternateText);
        WriteOptional(writer, "language"u8, node.Language ?? node.InferredLanguage);
        WriteOptional(writer, "uri"u8, node.LinkUri);
        WriteOptional(writer, "fieldLabel"u8, node.FieldLabel);
        if (node.Role == PdfSemanticRole.Heading && node.Level > 0)
        {
            writer.WriteNumber("level"u8, node.Level);
        }

        if (node.ListNumbering != PdfListNumbering.None)
        {
            writer.WriteString("numbering"u8, Name(node.ListNumbering.ToString()));
        }

        if (node.Pagination != PdfPaginationKind.None)
        {
            writer.WriteString("pagination"u8, Name(node.Pagination.ToString()));
        }
    }

    /// <summary>Writes a table cell's row, column, spans and scope.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    private static void WriteTablePosition(Utf8JsonWriter writer, PdfSemanticNode node)
    {
        if (node.Row < 0)
        {
            return;
        }

        writer.WriteNumber("row"u8, node.Row);
        writer.WriteNumber("column"u8, node.Column);
        writer.WriteNumber("rowSpan"u8, node.RowSpan);
        writer.WriteNumber("columnSpan"u8, node.ColumnSpan);
        if (node.Scope != PdfTableScope.None)
        {
            writer.WriteString("scope"u8, Name(node.Scope.ToString()));
        }
    }

    /// <summary>Writes a string property when it has a value.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The property's name.</param>
    /// <param name="value">The value, or <see langword="null"/> to write nothing.</param>
    private static void WriteOptional(Utf8JsonWriter writer, ReadOnlySpan<byte> name, string? value)
    {
        if (value is { Length: > 0 })
        {
            writer.WriteString(name, value);
        }
    }
}
