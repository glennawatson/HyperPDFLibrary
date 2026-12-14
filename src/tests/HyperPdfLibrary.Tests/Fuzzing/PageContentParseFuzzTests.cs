// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks operator recovery, cancellation and the state left behind by reusing a page parser.</summary>
public sealed class PageContentParseFuzzTests
{
    /// <summary>Parsing many operators can be cancelled without losing the last completed page.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task ReusedParserStartsAtTheFirstOperator() =>
        Gen.Byte.SampleAsync(static async extra =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var bytes = Encoding.ASCII.GetBytes($"{string.Concat(Enumerable.Repeat("0 i ", PageContentParse.CancellationInterval + extra))}0 0 1 1 re f /missing sh");
            var owner = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, bytes, 0);
            var scratch = new PageContentParseScratch();
            scratch.Clear();
            var parser = scratch.Parser;
            parser.Bind(owner, bytes, null, Matrix3x2.Identity, null);
            await Assert.That(() => PageContentParse.Parse(parser, new(true))).Throws<OperationCanceledException>();
            scratch.Clear();
            await Assert.That(() => parser.Owner).Throws<InvalidOperationException>();
            await Assert.That(() => parser.Content).Throws<InvalidOperationException>();
            await Assert.That(() => parser.Cache).Throws<InvalidOperationException>();
            await Assert.That(() => parser.Names).Throws<InvalidOperationException>();
            parser.Bind(owner, bytes, new(doc.Objects), Matrix3x2.Identity, null);
            var items = PageContentParse.Parse(parser, budget.Token);
            await Assert.That(items is [PdfPathObject, PdfShadingObject]).IsTrue();
            await Assert.That(((PdfShadingObject)items[^1]).Dictionary).IsNull();
        });

    /// <summary>Only errors in individual operands are recoverable. Cancellation and I/O failures escape the dispatcher.</summary>
    [Test]
    public void RecoveryDoesNotSwallowCancellation() =>
        Gen.Bool.Sample(static cancel =>
        {
            Exception[] recoverable =
            [
                new InvalidDataException(), new PdfException(), new ArgumentException(), new InvalidOperationException(),
                new NotSupportedException(), new FormatException(), new OverflowException(),
            ];
            try
            {
                return PageContentParse.IsRecoverable(recoverable[recoverable.Length]);
            }
            catch (IndexOutOfRangeException error)
            {
                return PageContentParse.IsRecoverable(error) && recoverable.All(PageContentParse.IsRecoverable)
                    && !PageContentParse.IsRecoverable(cancel ? new OperationCanceledException() : new IOException());
            }
        });

    /// <summary>An operator that cannot resolve its resource does not prevent the next operation from being read.</summary>
    [Test]
    public void MissingResourcesAndUnboundStateLeaveNoObjects() =>
        Gen.Bool.Sample(static haveTable =>
        {
            using var doc = StructureDocuments.Open("/Unused 4 0 R", "<< /Subtype /PS /Length 0 >>\nstream\n\nendstream");
            var bytes = "/unused sh"u8.ToArray();
            var page = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, bytes, 0);
            var state = new PageContentParseScratch().Parser;
            Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
            var reader = new ContentReader(bytes, doc.Objects.Names, operands);
            _ = reader.Next(out var op);
            PageContentParseDispatch.Dispatch(state, op, ref reader);
            state.Bind(page, bytes, null, Matrix3x2.Identity, null);
            var key = reader.Operand(0).Name;
            if (!PageContentParseObjects.FindResource(state, KnownName.XObject, key).IsNull)
            {
                return false;
            }

            var table = new PdfDictionary(doc.Objects);
            var resources = new PdfDictionary(doc.Objects);
            table.Set(key, doc.Catalog.GetRaw(doc.Objects.Names.Intern("Unused"u8)));
            if (haveTable)
            {
                resources.Set(KnownName.XObject, PdfValue.FromDictionary(table));
            }

            state.Bind(page, bytes, resources, Matrix3x2.Identity, null);
            PageContentParseDispatch.Dispatch(state, ContentOperator.PaintXObject, ref reader);
            PageContentParseText.Adjust(state, 1);
            return state.Objects.Count == 0 && PageContentParseObjects.FindResource(state, KnownName.XObject, key).IsNull != haveTable;
        });
}
