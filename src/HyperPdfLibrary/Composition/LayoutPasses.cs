// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Lays a document out as many times as it takes for page counts, contents, cross-references and balanced columns to settle:
/// each pass shows the values the pass before found, and the passes stop when two in a row find the same values, or when the
/// limit is reached. A document that shows none of these values is laid out once.
/// </summary>
[DebuggerDisplay("LayoutPasses: {Passes}")]
internal sealed class LayoutPasses
{
    /// <summary>Initializes a new instance of the <see cref="LayoutPasses"/> class.</summary>
    /// <param name="env">The environment of the last pass.</param>
    /// <param name="layout">The pages of the last pass.</param>
    /// <param name="passes">The number of passes.</param>
    private LayoutPasses(LayoutEnv env, DocumentLayout layout, int passes)
    {
        Env = env;
        Layout = layout;
        Passes = passes;
    }

    /// <summary>Gets the environment of the last pass.</summary>
    internal LayoutEnv Env { get; }

    /// <summary>Gets the pages of the last pass.</summary>
    internal DocumentLayout Layout { get; }

    /// <summary>Gets the number of passes.</summary>
    internal int Passes { get; }

    /// <summary>Lays a document out until its values settle.</summary>
    /// <param name="composition">The document.</param>
    /// <param name="options">How to lay it out.</param>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="cancellationToken">Cancels the layout between passes, blocks and pages.</param>
    /// <returns>The last pass.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="UnreachableException">Never: the last pass always returns.</exception>
    internal static LayoutPasses Run(PdfComposition composition, PdfComposeOptions options, bool tagged, CancellationToken cancellationToken)
    {
        var now = (options.Clock ?? TimeProvider.System).GetUtcNow();
        var limit = Math.Max(1, options.MaximumPasses);
        LayoutResolution? previous = null;
        for (var pass = 1; pass <= limit; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shared = new LayoutShared(options, previous);
            var env = new LayoutEnv(composition, now, tagged, shared, true);
            var layout = new DocumentLayout(env, cancellationToken);
            layout.Run();
            ReferenceCycles.Check(env);
            var settled = !shared.UsesForwardValues || (previous is not null && shared.Current.SameAs(previous));
            if (!settled && pass == limit)
            {
                var message = $"Page numbers, contents or references still changed after {limit} layout passes; the last pass was kept, so some may be out of date.";
                env.Report(PdfComposeIssue.LayoutNotSettled, PdfComposeSeverity.Warning, message);
            }

            if (settled || pass == limit)
            {
                return new(env, layout, pass);
            }

            previous = shared.Current;
        }

        throw new UnreachableException("The last pass always returns.");
    }
}
