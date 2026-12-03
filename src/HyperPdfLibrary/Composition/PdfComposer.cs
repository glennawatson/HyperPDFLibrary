// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Lays a <see cref="PdfComposition"/> out on pages of a document: sections with their own page setup, headers and footers
/// with page numbers and other fields, paragraphs with full formatting, lists, tab stops with leaders, footnotes, links,
/// bookmarks and an outline built from headings. In a tagged document headings, paragraphs, lists and links get structure
/// elements in reading order, and running headers, footers, borders and rules are artifacts.
/// </summary>
/// <remarks>
/// The whole document is laid out before any page is added. Values that depend on later pages, such as the page count, a table
/// of contents or a cross-reference, are settled by laying the document out again with the values the pass before found, up to
/// <see cref="PdfComposeOptions.MaximumPasses"/> times. Fields count only the pages this call adds.
/// </remarks>
public static class PdfComposer
{
    /// <summary>Lays a composition out as new pages of a document.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="composition">The content and styles.</param>
    /// <param name="options">How to lay it out, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the layout between blocks and pages.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="creator"/> or <paramref name="composition"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A style is missing, a style has no typeface, or two bookmarks have the same name.</exception>
    /// <exception cref="ArgumentException">A block or an inline is not one the library lays out.</exception>
    /// <exception cref="PdfCompositionException">The options are strict and the layout has notes at or above <see cref="PdfComposeOptions.StrictSeverity"/>; no page was added.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfComposeReport Compose(PdfDocumentCreator creator, PdfComposition composition, PdfComposeOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(creator);
        ArgumentNullException.ThrowIfNull(composition);
        options ??= PdfComposeOptions.Default;
        var passes = LayoutPasses.Run(composition, options, creator.Tags is not null, cancellationToken);
        var env = passes.Env;
        var pages = passes.Layout.Pages;
        ThrowIfStrict(options, CreateReport(passes));
        var firstPage = creator.PageCount;
        var state = new RenderState(creator);
        CompositionLayers.Create(state, env, creator);
        foreach (var plan in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var running = RunningRenderer.Build(env, plan, pages.Count, cancellationToken);
            _ = PageWriter.Write(state, plan, running);
        }

        CatalogWriter.Write(state, env, pages);
        PageLabelWriter.Write(creator, pages, firstPage);
        CompositionLayers.Finish(state, env, creator);
        foreach (var file in composition.AssociatedFiles)
        {
            _ = creator.AddAssociatedFile(file);
        }

        DocumentPartWriter.Write(creator, env, pages, state.PageIds);
        return CreateReport(passes) with { FirstPageIndex = firstPage, FormWidgets = [.. state.FormWidgets] };
    }

    /// <summary>
    /// Makes the interactive form fields a composition placed, with the library's form API: controls with the same name become one
    /// field with a widget for each, and radio buttons with the same name one group. Save the composed document, open it, and
    /// call this with the report <see cref="Compose"/> returned.
    /// </summary>
    /// <param name="document">The composed document, opened for editing.</param>
    /// <param name="report">The report of the composition.</param>
    /// <param name="cancellationToken">Cancels the work between fields.</param>
    /// <returns>The fields made, in the order their first widgets were placed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static Forms.PdfCreatedField[] AddFormFields(Document.PdfDocument document, PdfComposeReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var definitions = ComposedFormFields.CreateDefinitions(report);
        return definitions.Count == 0 ? [] : Forms.PdfFormFieldCreation.CreateFields(document, definitions, cancellationToken);
    }

    /// <summary>Lays a composition out as new pages of a document.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="composition">The content and styles.</param>
    /// <param name="options">How to lay it out, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the layout between blocks and pages.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="creator"/> or <paramref name="composition"/> is <see langword="null"/>.</exception>
    /// <exception cref="PdfCompositionException">The options are strict and the layout has notes at or above <see cref="PdfComposeOptions.StrictSeverity"/>; no page was added.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static ValueTask<PdfComposeReport> ComposeAsync(PdfDocumentCreator creator, PdfComposition composition, PdfComposeOptions? options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Compose(creator, composition, options, cancellationToken));
    }

    /// <summary>
    /// Lays a composition out without adding anything to the document: the report says how many pages it would take, where each
    /// named block would land and what could not be done as asked. Use it to check a report before writing it. Set
    /// <see cref="PdfComposeOptions.CaptureLayout"/> to get the places of named blocks.
    /// </summary>
    /// <param name="creator">The document whose fonts the styles use; nothing is added to it.</param>
    /// <param name="composition">The content and styles.</param>
    /// <param name="options">How to lay it out, or <see langword="null"/> for the defaults; <see cref="PdfComposeOptions.Strict"/> has no effect.</param>
    /// <param name="cancellationToken">Cancels the layout between blocks and pages.</param>
    /// <returns>What the layout would do.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="creator"/> or <paramref name="composition"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A style is missing or has no typeface.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfComposeReport Plan(PdfDocumentCreator creator, PdfComposition composition, PdfComposeOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(creator);
        ArgumentNullException.ThrowIfNull(composition);
        var passes = LayoutPasses.Run(composition, options ?? PdfComposeOptions.Default, creator.Tags is not null, cancellationToken);
        return CreateReport(passes);
    }

    /// <summary>Makes the report of a layout.</summary>
    /// <param name="passes">The layout.</param>
    /// <returns>The report.</returns>
    private static PdfComposeReport CreateReport(LayoutPasses passes)
    {
        var shared = passes.Env.Shared;
        return new(passes.Layout.Pages.Count, [.. shared.Warnings]) { Diagnostics = [.. shared.Diagnostics], Blocks = shared.GetBlocks(), Passes = passes.Passes };
    }

    /// <summary>Fails a strict composition whose layout has notes at or above the strict severity.</summary>
    /// <param name="options">The options.</param>
    /// <param name="report">The layout's report.</param>
    /// <exception cref="PdfCompositionException">The composition is strict and a note is serious enough.</exception>
    private static void ThrowIfStrict(PdfComposeOptions options, PdfComposeReport report)
    {
        if (!options.Strict)
        {
            return;
        }

        foreach (var diagnostic in report.Diagnostics)
        {
            if (diagnostic.Severity >= options.StrictSeverity)
            {
                throw new PdfCompositionException(report);
            }
        }
    }
}
