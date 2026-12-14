// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Generates files whose page tree root is lost, with any parent links, and checks which node the search picks.</summary>
public sealed class PageTreeRootSearchFuzzTests
{
    /// <summary>The object number of the first node; the catalog is object 1.</summary>
    private const int FirstNode = 2;

    /// <summary>The most nodes generated.</summary>
    private const int MostNodes = 6;

    /// <summary>The number of graphs tried.</summary>
    private const int Samples = 3000;

    /// <summary>A node of any kind, with any parent and with or without kids.</summary>
    private static readonly Gen<Node> Nodes = Gen.Select(
        Gen.Enum<NodeKind>(),
        Gen.Enum<ParentKind>(),
        Gen.Int[1, MostNodes + FirstNode],
        Gen.Bool,
        static (kind, parent, target, kids) => new Node(kind, parent, target, kids));

    /// <summary>What a node says it is.</summary>
    private enum NodeKind
    {
        /// <summary>A dictionary with no type.</summary>
        Untyped = 0,

        /// <summary>A page.</summary>
        Page = 1,

        /// <summary>A page tree node.</summary>
        Pages = 2,

        /// <summary>A number rather than a dictionary.</summary>
        Number = 3,
    }

    /// <summary>What a node's parent entry holds.</summary>
    private enum ParentKind
    {
        /// <summary>No entry.</summary>
        Absent = 0,

        /// <summary>A reference to an object, which may be the catalog, itself or missing.</summary>
        Reference = 1,

        /// <summary>A dictionary written in place.</summary>
        Direct = 2,
    }

    /// <summary>
    /// The root is the first parentless page tree node with kids; failing that, the highest node with kids that the first
    /// usable page leads up to without passing the catalog.
    /// </summary>
    [Test]
    public void TheRootIsFoundFromTheNodes() =>
        Gen.Select(Nodes.Array[1, MostNodes], Gen.Bool).Sample(
            static (nodes, catalogHasKids) =>
            {
                var catalog = catalogHasKids ? "<< /Type /Pages /Kids [2 0 R] >>" : "<< /Type /Catalog >>";
                var bytes = MiniPdf.Build([catalog, .. nodes.Select(Write)]);
                using var store = StoreOpening.Open(bytes, null);
                return PageTreeRootSearch.Find(store) == Expected(nodes);
            },
            iter: Samples);

    /// <summary>A catalog that names no usable page tree is read through the one found, when there is one.</summary>
    [Test]
    public void TheFoundRootIsReadWhenTheCatalogNamesNone() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(string.Empty, "/Pages 99 0 R", "/Pages 2 0 R")),
            Gen.Const(shape.Flag()),
            Gen.Int[1, MostNodes])).Sample(static (pointer, tree, count) =>
        {
            var numbers = Enumerable.Range(FirstNode + 1, tree ? count : 0).ToArray();
            var kids = string.Join(' ', numbers.Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
            var root = tree ? string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {count} >>") : "<< >>";
            var file = MiniPdf.Build([$"<< /Type /Catalog {pointer} >>", root, .. numbers.Select(static _ => "<< /Type /Page /Parent 2 0 R >>")]);
            try
            {
                using var document = PdfDocumentReader.Open(file, null);
                return tree ? document.PageCount == numbers.Length : document.PageCount <= 1;
            }
            catch (PdfException)
            {
                return !tree;
            }
        });

    /// <summary>Writes a node's object body.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The body.</returns>
    private static string Write(Node node)
    {
        if (node.Kind == NodeKind.Number)
        {
            return "7";
        }

        var body = new StringBuilder("<<");
        _ = body.Append(node.Kind switch
        {
            NodeKind.Page => " /Type /Page",
            NodeKind.Pages => " /Type /Pages",
            _ => string.Empty,
        });
        _ = body.Append(node.Parent switch
        {
            ParentKind.Reference => string.Create(CultureInfo.InvariantCulture, $" /Parent {node.Target} 0 R"),
            ParentKind.Direct => " /Parent << >>",
            _ => string.Empty,
        });
        _ = body.Append(node.Kids ? " /Kids []" : " /Kids 0");
        return body.Append(" >>").ToString();
    }

    /// <summary>Works out the root from the generated nodes.</summary>
    /// <param name="nodes">The nodes, from object 2.</param>
    /// <returns>The root's number, or 0.</returns>
    private static int Expected(Node[] nodes)
    {
        for (var index = 0; index < nodes.Length; index++)
        {
            if (nodes[index] is { Kind: NodeKind.Pages, Parent: ParentKind.Absent, Kids: true })
            {
                return index + FirstNode;
            }
        }

        for (var index = 0; index < nodes.Length; index++)
        {
            if (nodes[index].Kind == NodeKind.Page && Topmost(nodes, nodes[index]) is var top and > 0)
            {
                return top;
            }
        }

        return 0;
    }

    /// <summary>Follows parents while they name a dictionary other than the catalog, and keeps the last if it has kids.</summary>
    /// <param name="nodes">The nodes.</param>
    /// <param name="page">The page to start at.</param>
    /// <returns>The top node's number, or 0.</returns>
    private static int Topmost(Node[] nodes, Node page)
    {
        var top = 0;
        var current = page;
        for (var depth = 0; depth < PdfLimits.MaxPageTreeDepth; depth++)
        {
            var index = current.Target - FirstNode;
            if (current.Parent != ParentKind.Reference || index < 0 || index >= nodes.Length || nodes[index].Kind == NodeKind.Number)
            {
                break;
            }

            top = current.Target;
            current = nodes[index];
        }

        return top > 0 && current.Kids ? top : 0;
    }

    /// <summary>One generated node.</summary>
    /// <param name="Kind">What it says it is.</param>
    /// <param name="Parent">What its parent entry holds.</param>
    /// <param name="Target">The object a parent reference names.</param>
    /// <param name="Kids">Whether /Kids is an array.</param>
    private sealed record Node(NodeKind Kind, ParentKind Parent, int Target, bool Kids);
}
