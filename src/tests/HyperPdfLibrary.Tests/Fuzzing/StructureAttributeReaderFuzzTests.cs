// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how structure attributes choose their owner, distinguish omission and select a value from several sources.</summary>
public sealed class StructureAttributeReaderFuzzTests
{
    /// <summary>The layout attribute owner.</summary>
    private const string Layout = "Layout";

    /// <summary>The table attribute owner.</summary>
    private const string Table = "Table";

    /// <summary>The footnote and endnote attribute owner.</summary>
    private const string Note = "FENote";

    /// <summary>A short private owner name.</summary>
    private const string Private = "Private";

    /// <summary>A private name longer than the longest standard owner.</summary>
    private const string LongOwner = "LongPrivateOwner";

    /// <summary>Values for all five standard attribute groups. A reader must keep only those allowed for the owner.</summary>
    private const string Values = "/Placement /Block /BBox [0 0 1 1] /Scope /Both /Summary (caption) /ListNumbering /Disc /ContinuedList false /ContinuedFrom <FF01> /NoteType /Endnote /Role /rb";

    /// <summary>A namespace with just a byte-order mark has bytes but no owner name.</summary>
    [Test]
    public void ByteOrderMarkAloneDoesNotSelectAnAttributeOwner() =>
        Gen.OneOf("FEFF", "EFBBBF").Sample(static marker =>
        {
            using var doc = StructureDocuments.Open($"/A << /O /NSO /NS << /NS <{marker}> >> {Values} >>");
            var names = doc.Objects.Names;
            var reader = new StructureAttributeReader(new(names), names, null);
            using var budget = FuzzInputs.Budget();
            var result = reader.Read(doc.Catalog, budget.Token);
            return result.Placement.Length == 0 && !result.HasContinuedFrom;
        });

    /// <summary>Literal and Unicode namespace strings name the same owner as its PDF name. Private owners cannot supply standard layout or table attributes.</summary>
    [Test]
    public void NamespaceSpellingSelectsOnlyAllowedAttributes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Layout, Table, "List", "PrintField", Note, "Artifact", Private, LongOwner, string.Empty)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (owner, namespaced, unicode) =>
            {
                var spelling = unicode ? $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(owner))}>" : $"({owner})";
                var name = namespaced ? $"/O /NSO /NS << /NS {spelling} >>" : $"/O /{owner}";
                using var doc = StructureDocuments.Open($"/A << {name} {Values} >>");
                var names = doc.Objects.Names;
                var reader = new StructureAttributeReader(new(names), names, null);
                using var budget = FuzzInputs.Budget();
                var attributes = reader.Read(doc.Catalog, budget.Token);
                var list = owner is "List" or Note or Private or LongOwner;
                var field = owner is Note or "PrintField" or Private or LongOwner;
                return attributes.Placement == (owner == Layout ? "Block" : string.Empty) && attributes.BoundingBox.HasValue == (owner == Layout)
                    && attributes.Scope == (owner == Table ? PdfTableScope.Both : PdfTableScope.None) && attributes.Summary == (owner == Table ? "caption" : string.Empty)
                    && attributes.ListNumbering == (list ? "Disc" : string.Empty) && attributes.HasContinuedFrom == list && attributes.ContinuedList == (list ? false : (bool?)null)
                    && (!list || attributes.ContinuedFromId.SequenceEqual([byte.MaxValue, (byte)1])) && attributes.PrintField.Role == (field ? "rb" : null)
                    && reader.NoteType == (owner == Note ? PdfNoteType.Endnote : PdfNoteType.None);
            });

    /// <summary>Higher priority values override each lower priority attribute independently. Damaged values leave room for a class default.</summary>
    [Test]
    public void OwnAndClassAttributesUseTheLastValidValue() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("Footnote", "Endnote", "None", "Other")),
            Gen.Const(shape.Pick("Row", "Column", "Both", "Unknown")),
            Gen.Byte))
            .Sample(static (own, array, note, scope, span) =>
            {
                var local = string.Create(
                    CultureInfo.InvariantCulture,
                    $"<< /Scope /{scope} /Headers [(first) false (last)] /RowSpan {span} /NoteType /{note} /ContinuedList true /ContinuedFrom (local) >>");
                var attributes = own ? $"/A [0 << /ContinuedList false /ContinuedFrom (earlier) >> {local}]" : "/A [0 << /O /NSO >>]";
                var classes = array ? "[/Unknown 0 /Default 1]" : "/Default";
                using var doc = StructureDocuments.Open(
                    $"{attributes} /C {classes} /ClassMap << /Default [<< /Scope /Both /RowSpan -1 /NoteType /Endnote /ContinuedList null /ContinuedFrom 1 /Headers [] >>] >>");
                var names = doc.Objects.Names;
                var reader = new StructureAttributeReader(new(names), names, doc.Catalog.GetDictionary(KnownName.ClassMap));
                var value = reader.Read(doc.Catalog);
                var expectedScope = !own ? PdfTableScope.Both : scope switch { "Row" => PdfTableScope.Row, "Column" => PdfTableScope.Column, _ => PdfTableScope.Both };
                var expectedNote = !own ? PdfNoteType.Endnote : note switch { "Footnote" => PdfNoteType.Footnote, "None" => PdfNoteType.None, _ => PdfNoteType.Endnote };
                return value.Scope == expectedScope && reader.NoteType == expectedNote && value.RowSpan == (own ? Math.Max((int)span, 1) : 1)
                    && value.Headers.SequenceEqual(own ? ["first", "last"] : Array.Empty<string>()) && value.ContinuedList == (own ? true : (bool?)null)
                    && value.HasContinuedFrom == own && (!own || value.ContinuedFromId.SequenceEqual("local"u8));
            });
}
