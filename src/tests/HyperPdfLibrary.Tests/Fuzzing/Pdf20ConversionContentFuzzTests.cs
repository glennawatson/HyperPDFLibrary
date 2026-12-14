// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks collection of content references and rewriting of fill operators apart from names and strings.</summary>
public sealed class Pdf20ConversionContentFuzzTests
{
    /// <summary>The number of generated graphs for the document-level checks.</summary>
    private const int GraphSamples = 12;

    /// <summary>The graph reaches the cancellation check while rewriting the final reachable form.</summary>
    [Test]
    public void RewritesFormsAcrossLargeGraphs() =>
        Gen.Byte.Sample(
            static extra =>
            {
                const int CheckInterval = 64;
                var pdf = new RenderTestPdf(1, 1);
                var references = new StringBuilder();
                for (var i = 0; i < CheckInterval + extra; i++)
                {
                    var number = pdf.AddObject($"({i})");
                    _ = references.Append($"{number} 0 R ");
                }

                var form = pdf.AddStream("/Subtype /Form /BBox [0 0 1 1]", "0 0 1 1 re F");
                pdf.CatalogEntries = $"/Extra [{references}{form} 0 R]";
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                Pdf20ConversionContent.Apply(session);
                var stream = StoreReading.Resolve(document.Objects, PdfValue.FromReference(new(form, 0))).AsStream();
                return session.GetChanges().Single().Clause == "8.5.3.1" && stream!.DecodeToArray().AsSpan().SequenceEqual("0 0 1 1 re f"u8);
            },
            iter: GraphSamples);

    /// <summary>A stream that cannot be read is not replaced, and a cancelled read is not mistaken for damaged content.</summary>
    /// <param name="cancellationToken">Cancels opening the input.</param>
    [Test]
    public void FailedReadDoesNotReplaceContent(CancellationToken cancellationToken) =>
        Gen.Byte.Sample(
            value =>
            {
                using var document = PdfDocumentReader.OpenWith(new RenderTestPdf(1, 1).ToBytes(), new() { CancellationToken = cancellationToken });
                using var backing = new MemoryStream([value]);
                PdfStream stream;
                using (var source = new StreamPdfByteSource(backing))
                {
                    stream = new(new(null), source, 0, 1, default, false);
                }

                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                if (Pdf20ConversionContent.Rewrite(session, default, stream))
                {
                    return false;
                }

                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                var cancelledSession = new Pdf20ConversionSession(document, cancelled.Token);
                var readable = new PdfStream(new(null), [value]);
                readable.Dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.ASCIIHexDecode));
                try
                {
                    _ = Pdf20ConversionContent.Rewrite(cancelledSession, default, readable);
                    return false;
                }
                catch (OperationCanceledException ex)
                {
                    return ex.CancellationToken == cancelled.Token;
                }
            },
            iter: GraphSamples);

    /// <summary>Only actual indirect references in a page or glyph procedure dictionary identify content streams.</summary>
    [Test]
    public void ContentReferencesAreCollectedOnce() =>
        Gen.Byte.Sample(static number =>
        {
            var id = new PdfObjectId(number + 1, 0);
            var reference = PdfValue.FromReference(id);
            var found = new HashSet<PdfObjectId>();
            var dictionary = new PdfDictionary(null);
            Pdf20ConversionContent.AddReferencedContent(found, null);
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            dictionary.Set(KnownName.Contents, PdfValue.FromArray(new(null, [reference, PdfValue.FromInteger(number), reference])));
            Pdf20ConversionContent.AddReferencedContent(found, dictionary);
            if (!found.SetEquals([id]))
            {
                return false;
            }

            found.Clear();
            dictionary = new(null);
            dictionary.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Type3));
            Pdf20ConversionContent.AddReferencedContent(found, dictionary);
            var procedures = new PdfDictionary(null);
            procedures.Set(KnownName.A, reference);
            procedures.Set(KnownName.B, PdfValue.FromInteger(number));
            dictionary.Set(KnownName.CharProcs, PdfValue.FromDictionary(procedures));
            Pdf20ConversionContent.AddReferencedContent(found, dictionary);
            return found.SetEquals([id]);
        });

    /// <summary>The canonical spelling affects only an operator token and rewriting twice makes no further changes.</summary>
    [Test]
    public void FillRewritingSkipsOperandsAndComments() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (upper, value) =>
        {
            var prefix = $"% F{value:X2}\n/F{value:X2} 1 Tf (F) Tj 0 0 1 1 re ";
            var raw = Encoding.ASCII.GetBytes($"{prefix}{(upper ? 'F' : 'f')}\n");
            var names = new PdfNameTable();
            return Pdf20ConversionContent.ReplaceFill(raw, names) == upper && Encoding.ASCII.GetString(raw) == $"{prefix}f\n"
                && !Pdf20ConversionContent.ReplaceFill(raw, names);
        });
}
