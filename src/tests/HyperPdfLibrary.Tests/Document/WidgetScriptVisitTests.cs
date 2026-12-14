// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>Tests for the arguments <see cref="PdfDocumentContent.VisitWidgetScripts{TVisitor}"/> refuses.</summary>
public sealed class WidgetScriptVisitTests
{
    /// <summary>A null document is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NullDocumentIsRefused() =>
        await Assert.That(static () =>
        {
            var visitor = default(CountingVisitor);
            return PdfDocumentContent.VisitWidgetScripts(null!, 0, ref visitor, CancellationToken.None);
        }).Throws<ArgumentNullException>();

    /// <summary>A visitor that counts the scripts it is given.</summary>
    private struct CountingVisitor : IWidgetScriptVisitor
    {
        /// <summary>Gets the number of scripts visited.</summary>
        public int Count { get; private set; }

        /// <inheritdoc/>
        public bool Visit(ReadOnlySpan<char> script)
        {
            Count++;
            return true;
        }
    }
}
