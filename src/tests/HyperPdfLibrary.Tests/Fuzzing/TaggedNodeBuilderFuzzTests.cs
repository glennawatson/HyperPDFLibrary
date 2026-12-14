// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks a tag's membership in the reading order and ownership of marked content on the page.</summary>
public sealed class TaggedNodeBuilderFuzzTests
{
    /// <summary>Empty cells belong to their page, as do tags with alternate or replacement text. Artifacts never become reading nodes.</summary>
    [Test]
    public void EmptyElementsNeedASemanticReasonToBeRead() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                PdfStructureType.Artifact,
                PdfStructureType.Paragraph,
                PdfStructureType.TableHeaderCell,
                PdfStructureType.TableDataCell)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (type, onPage, alt, actual, box) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var builder = new TaggedNodeBuilder(doc, 0);
            var tag = new PdfStructureElement(doc.Catalog, default, null)
            {
                Type = type,
                PageIndex = onPage ? 0 : 1,
                ActualText = actual ? "replacement" : null,
                AlternateText = alt ? "alternative" : null,
                Attributes = PdfStructureAttributes.None with { BoundingBox = box ? new(0, 0, 1, 1) : null },
            };
            var node = builder.BuildElement(tag, budget.Token);
            var expected = onPage && type != PdfStructureType.Artifact && (alt || actual || type is PdfStructureType.TableDataCell or PdfStructureType.TableHeaderCell);
            return (node is not null) == expected && (node is null || node.Bounds.IsEmpty != box);
        });

    /// <summary>Multiple references to an MCID emit one leaf. Missing page numbers are accepted, but references to another page are not.</summary>
    [Test]
    public void MarkedContentBelongsToItsFirstMatchingKid() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(-1, 0, 1)), Gen.Const(shape.Pick(-1, 0, int.MaxValue)))).Sample(static (page, mcid) =>
        {
            using var doc = TaggedTestDocument.Open(TaggedSamples.Basic());
            using var budget = FuzzInputs.Budget();
            var builder = new TaggedNodeBuilder(doc, 0);
            var tag = new PdfStructureElement(doc.Catalog, default, null) { Type = PdfStructureType.Paragraph };
            var kid = new PdfStructureKid(PdfStructureKidKind.MarkedContent, null, page, mcid, default, default);
            tag.AddKid(default);
            tag.AddKid(kid with { Kind = (PdfStructureKidKind)int.MaxValue });
            tag.AddKid(kid);
            tag.AddKid(kid);
            var node = builder.BuildElement(tag, budget.Token);
            return page <= 0 && mcid == 0 ? node is { Children.Count: 1 } && node.Text == TaggedSamples.Title : node is null;
        });

    /// <summary>The two build entry points return the same root roles, text and node order for links, forms, tables and lists.</summary>
    [Test]
    public void CancellationAwareAndDefaultBuildProduceTheSameNodes() =>
        Gen.OneOf(TaggedSamples.TableAndList, TaggedSamples.LinksAndForms, TaggedSamples.Cycles, TaggedSamples.Basic).Sample(static make =>
        {
            using var doc = TaggedTestDocument.Open(make());
            using var budget = FuzzInputs.Budget();
            var tree = PdfStructureTree.Load(doc)!;
            List<PdfSemanticNode> expected = [];
            List<PdfSemanticNode> result = [];
            new TaggedNodeBuilder(doc, 0).Build(tree, expected);
            new TaggedNodeBuilder(doc, 0).Build(tree, result, budget.Token);
            return result.Select(static node => node.Text).SequenceEqual(expected.Select(static node => node.Text))
                && result.Select(static node => node.Role).SequenceEqual(expected.Select(static node => node.Role));
        });
}
