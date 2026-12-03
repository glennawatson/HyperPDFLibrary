// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>Writes a laid out page to the document: its stationery, running content and commands, inside marked content when the document is tagged.</summary>
internal static class PageWriter
{
    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>Writes a page.</summary>
    /// <param name="state">What the commands need.</param>
    /// <param name="plan">The page.</param>
    /// <param name="running">The commands of the page's header and footer.</param>
    /// <returns>The page's object.</returns>
    internal static PdfObjectId Write(RenderState state, PagePlan plan, List<DrawCommand> running)
    {
        var setup = plan.Section.Setup;
        var canvas = state.Creator.BeginPage(setup.PageWidth, setup.PageHeight);
        try
        {
            state.PendingLinks.Clear();
            state.PageNumber = plan.Number;
            var marked = new MarkedContentState();
            var stationery = plan.Section.Section.Stationery;
            if (stationery?.GetBackground(plan.SectionPage, plan.Number) is { } background)
            {
                DrawStationery(ref canvas, state, background, stationery.Fit, setup);
            }

            WriteCommands(ref canvas, state, marked, running);
            WriteCommands(ref canvas, state, marked, plan.Commands);
            marked.Close(ref canvas);
            if (stationery?.Foreground is { } foreground)
            {
                DrawStationery(ref canvas, state, foreground, stationery.Fit, setup);
            }

            LinkAnnotations.AddAll(ref canvas, state);
            var id = canvas.Finish();
            state.PageIds.Add(id);
            return id;
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Writes commands, in order.</summary>
    /// <param name="canvas">The page.</param>
    /// <param name="state">What the commands need.</param>
    /// <param name="marked">The open marked content.</param>
    /// <param name="commands">The commands.</param>
    private static void WriteCommands(ref PdfPageCanvas canvas, RenderState state, MarkedContentState marked, List<DrawCommand> commands)
    {
        foreach (var command in commands)
        {
            if (command is LayerCommand)
            {
                // A layer's marked content wraps whole structure content, so whatever is open closes first.
                marked.Close(ref canvas);
            }

            marked.Enter(ref canvas, state, command);
            command.Write(ref canvas, state);
        }
    }

    /// <summary>Draws a stationery page, sized to the page, as a pagination artifact.</summary>
    /// <param name="canvas">The page.</param>
    /// <param name="state">What the commands need.</param>
    /// <param name="page">The stationery page.</param>
    /// <param name="fit">How it is sized.</param>
    /// <param name="setup">The page's setup.</param>
    private static void DrawStationery(ref PdfPageCanvas canvas, RenderState state, PdfImportedPage page, PdfStationeryFit fit, PdfPageSetup setup)
    {
        var scaleX = setup.PageWidth / page.Width;
        var scaleY = setup.PageHeight / page.Height;
        var x = 0F;
        var y = 0F;
        switch (fit)
        {
            case PdfStationeryFit.ActualSize:
            {
                scaleX = 1F;
                scaleY = 1F;
                break;
            }

            case PdfStationeryFit.Contain:
            {
                var scale = MathF.Min(scaleX, scaleY);
                scaleX = scale;
                scaleY = scale;
                x = (setup.PageWidth - (page.Width * scale)) * Half;
                y = (setup.PageHeight - (page.Height * scale)) * Half;
                break;
            }

            default:
            {
                // Stretch keeps the scales that fill the page in each direction.
                break;
            }
        }

        var tagged = state.Creator.Tags is not null;
        if (tagged)
        {
            canvas.BeginArtifact(PdfArtifactKind.Pagination);
        }

        canvas.DrawForm(page.Form, scaleX, 0F, 0F, scaleY, x, y);
        if (tagged)
        {
            canvas.EndArtifact();
        }
    }
}
