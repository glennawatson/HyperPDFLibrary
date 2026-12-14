// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks checking, colorant walks and prefetching over generated, oversized, deep and cancelled input.</summary>
public sealed class PdfDocumentFaultFuzzTests
{
    /// <summary>More requests than checking or walking any of the files makes.</summary>
    private const int Requests = 60;

    /// <summary>The most objects a generated page leads to.</summary>
    private const int MostObjects = 6;

    /// <summary>The object number of the page.</summary>
    private const int Page = 3;

    /// <summary>The object number of the first linked object.</summary>
    private const int FirstLinked = 4;

    /// <summary>The deepest array nesting generated, past the prefetch limit.</summary>
    private const int Deepest = 20;

    /// <summary>The nesting the prefetch walk follows references through.</summary>
    private const int FollowedNesting = 6;

    /// <summary>The longest content generated.</summary>
    private const int LongestContent = 200;

    /// <summary>The last kind of exception generated that describes damage.</summary>
    private const int LastDamage = 2;

    /// <summary>The most bytes the decode budget falls short of the page hints.</summary>
    private const int LongestShortfall = 8;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 600;

    /// <summary>The keys of the generated references.</summary>
    private static readonly string[] Keys = ["Other", "Resources", "Parent", "Thumb", "Kids", "Pages", "ColorSpace", "SeparationInfo", "First", "Next"];

    /// <summary>The keys that lead out of a page, which page prefetching never follows.</summary>
    private static readonly string[] Outward = ["Parent", "Thumb", "Next"];

    /// <summary>A reference from the page: under a key, to an object, inside some arrays.</summary>
    private static readonly Gen<Link> Links = Gen.Select(Gen.Int[0, 9], Gen.Int[0, MostObjects - 1], Gen.Int[0, Deepest], static (key, target, depth) => new Link(key, target, depth));

    /// <summary>A linked object.</summary>
    private static readonly Gen<Node> Nodes = Gen.Select(Gen.Enum<NodeType>(), Links.Array[0, 2], static (type, links) => new Node(type, links));

    /// <summary>A linked object's type.</summary>
    private enum NodeType
    {
        /// <summary>A plain dictionary.</summary>
        Plain = 0,

        /// <summary>A page.</summary>
        Page = 1,

        /// <summary>A page tree node.</summary>
        Pages = 2,

        /// <summary>A number.</summary>
        Number = 3,
    }

    /// <summary>
    /// Loading ahead stays within the budget, and with room for everything loads what the page refers to except what lies
    /// outside the page.
    /// </summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PrefetchingStaysWithinTheBudget(CancellationToken cancellationToken) =>
        Gen.Select(
            Links.Array[0, MostObjects],
            Nodes.Array[MostObjects],
            Gen.OneOf(Gen.Const(PdfPrefetchKind.Page), Gen.Const(PdfPrefetchKind.Separation)),
            Gen.OneOf(Gen.Double[0, 1], Gen.Const(1.0))).SampleAsync(
            async (links, nodes, kind, share) =>
            {
                var bytes = LinkedFile(links, nodes, 1);
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(bytes);
                using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                var page = PdfDocumentPages.GetPage(document, 0).Dictionary;
                source.Budget = (long)(share * bytes.Length);
                source.Loaded.Clear();
                await PdfPrefetcher.PrefetchAsync(document.Objects, page, kind, cancellationToken);
                var loaded = source.Loaded.Sum(static range => range.Length);
                return share < 1
                    ? loaded <= source.Budget
                    : kind == PdfPrefetchKind.Separation
                        || links.DistinctBy(static link => link.Key).Where(static link => !Outward.Contains(Keys[link.Key]) && link.Depth <= FollowedNesting)
                            .All(link => Covers(source.Loaded, document, FirstLinked + link.Target));
            },
            iter: Samples);

    /// <summary>A free entry is nothing to check, and content past the decode budget is reported.</summary>
    [Test]
    public void CheckingReportsContentPastTheBudget() =>
        Gen.Select(Gen.Int[1, LongestContent], Gen.Int[1, LongestContent]).Sample(
            static (length, budget) =>
            {
                using var document = PdfDocumentReader.OpenWith(LinkedFile([], [], length), new() { MaxDecompressedBytes = budget });
                var checker = PdfDocumentChecker.Rent(document, PdfCheckOptions.Default, CancellationToken.None);
                checker.CheckObject(0);
                var report = PdfDocumentCheck.Check(document, PdfCheckOptions.Default);
                var painted = PdfDocumentColorants.GetPageColorants(document, 0).Length;
                var past = Content(length).Length > budget;
                return report.Faults.Any(static fault => fault.Code == PdfDiagnosticCode.BadContentStream) == past && (!past || painted == 0);
            },
            iter: Samples);

    /// <summary>Page hints that are missing, or longer than the decode budget, are reported.</summary>
    /// <param name="cancellationToken">Cancels measuring.</param>
    [Test]
    public void CheckingReportsUnreadableHints(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Int[1, LongestShortfall]).Sample(
            (missing, shortfall) =>
            {
                var bytes = LinearizedDocuments.Create(false);
                var options = new PdfOpenOptions();
                if (missing)
                {
                    bytes = PdfLinearizationTableFuzzTests.WithoutHintRange(bytes);
                }
                else
                {
                    using var measured = PdfDocumentReader.Open(bytes, null);
                    var offset = PdfDocumentLinearization.GetInfo(measured)!.Hints[0].Offset;
                    var length = PdfLinearizationTableFuzzTests.StreamAt(measured, offset).DecodeToArray(cancellationToken).Length;
                    options = new() { MaxDecompressedBytes = length - shortfall };
                }

                using var document = PdfDocumentReader.OpenWith(bytes, options);
                var report = PdfDocumentCheck.Check(document, PdfCheckOptions.Default);
                return report.Faults.Any(static fault => fault.Code == PdfDiagnosticCode.BadLinearization);
            },
            iter: Samples);

    /// <summary>Only exceptions that describe damage are reported as faults, whatever their message.</summary>
    [Test]
    public void OnlyDamageIsReported() =>
        Gen.Select(Gen.Int[0, 4], Gen.String).Sample(
            static (kind, message) =>
            {
                Exception exception = kind switch
                {
                    0 => new PdfException(message),
                    1 => new InvalidDataException(message),
                    LastDamage => new OverflowException(message),
                    LastDamage + 1 => new OperationCanceledException(message),
                    _ => new InvalidOperationException(message),
                };
                return PdfDocumentChecker.IsDamage(exception) == kind <= LastDamage;
            },
            iter: Samples);

    /// <summary>Cancelling at any request ends a check or a colorant walk with the cancellation, or after it finished.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task CancellationReachesTheCaller(CancellationToken cancellationToken) =>
        Gen.Select(Links.Array[0, MostObjects], Nodes.Array[MostObjects], Gen.Int[1, Requests], Gen.Bool).SampleAsync(
            async (links, nodes, at, colorants) =>
            {
                using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(LinkedFile(links, nodes, LongestContent));
                using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                var count = 0;
                source.Accessed = () =>
                {
                    count++;
                    if (count == at)
                    {
                        cancelled.Cancel();
                    }
                };
                try
                {
                    if (colorants)
                    {
                        _ = await PdfDocumentColorants.GetPageColorantsAsync(document, 0, cancelled.Token);
                    }
                    else
                    {
                        _ = await PdfDocumentCheck.CheckAsync(document, PdfCheckOptions.Default, cancelled.Token);
                    }

                    return true;
                }
                catch (OperationCanceledException)
                {
                    return cancelled.IsCancellationRequested;
                }
            },
            iter: Samples);

    /// <summary>Determines whether a loaded range holds the start of an object.</summary>
    /// <param name="ranges">The ranges.</param>
    /// <param name="document">The document.</param>
    /// <param name="number">The object.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    private static bool Covers(List<PdfByteRange> ranges, PdfDocument document, int number)
    {
        var offset = StoreRevisions.GetDefinitionOffset(document.Objects, number);
        return ranges.Exists(range => range.Offset <= offset && offset < range.Offset + range.Length);
    }

    /// <summary>Writes page content of at least a length.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The content.</returns>
    private static string Content(int length)
    {
        var content = new StringBuilder("0 0 1 rg 0 0 5 5 re f");
        while (content.Length < length)
        {
            _ = content.Append(" 0 0 1 1 re f");
        }

        return content.ToString();
    }

    /// <summary>Writes references as dictionary entries, one per key.</summary>
    /// <param name="links">The references.</param>
    /// <returns>The entries.</returns>
    private static string Entries(Link[] links)
    {
        var entries = new StringBuilder();
        foreach (var link in links.DistinctBy(static link => link.Key))
        {
            var open = new string('[', link.Depth);
            var close = new string(']', link.Depth);
            _ = entries.Append(CultureInfo.InvariantCulture, $" /{Keys[link.Key]} {open}{FirstLinked + link.Target} 0 R{close}");
        }

        return entries.ToString();
    }

    /// <summary>Writes the page, leaving out any generated parent so the page tree stays whole.</summary>
    /// <param name="links">The references.</param>
    /// <returns>The body.</returns>
    private static string PageBody(Link[] links)
    {
        var entries = Entries([.. links.Where(static link => Keys[link.Key] != "Parent")]);
        return string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Contents {FirstLinked + MostObjects} 0 R /MediaBox [0 0 10 10]{entries} >>");
    }

    /// <summary>Builds a one page file whose page leads to generated objects.</summary>
    /// <param name="links">The page's references.</param>
    /// <param name="nodes">The objects.</param>
    /// <param name="length">The content length.</param>
    /// <returns>The file.</returns>
    private static byte[] LinkedFile(Link[] links, Node[] nodes, int length)
    {
        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            PageBody(links),
        ];
        for (var i = 0; i < MostObjects; i++)
        {
            var node = i < nodes.Length ? nodes[i] : new(NodeType.Number, []);
            var type = node.Type switch
            {
                NodeType.Page => " /Type /Page",
                NodeType.Pages => " /Type /Pages",
                _ => string.Empty,
            };
            objects.Add(node.Type == NodeType.Number ? "7" : $"<<{type}{Entries(node.Links)} >>");
        }

        objects.Add(MiniPdf.Stream(string.Empty, Content(length)));
        return MiniPdf.Build([.. objects]);
    }

    /// <summary>A generated reference.</summary>
    /// <param name="Key">The key's index.</param>
    /// <param name="Target">The linked object's index.</param>
    /// <param name="Depth">The arrays around the reference.</param>
    private sealed record Link(int Key, int Target, int Depth);

    /// <summary>A generated object.</summary>
    /// <param name="Type">Its type.</param>
    /// <param name="Links">Its references.</param>
    private sealed record Node(NodeType Type, Link[] Links);
}
