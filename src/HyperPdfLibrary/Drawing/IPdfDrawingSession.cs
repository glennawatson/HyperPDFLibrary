// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Drawing;

/// <summary>A drawing session for one calling thread that borrows target pixels only until each draw call returns.</summary>
public interface IPdfDrawingSession
{
    /// <summary>Draws recorded page content into the caller's target buffer.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="annotations">The optional annotation recording.</param>
    /// <param name="matrix">The page transform.</param>
    /// <param name="target">The caller-owned raster target, which is borrowed only until this call returns.</param>
    /// <param name="grayscale">Whether to convert to grayscale.</param>
    /// <returns>Whether the target was drawn.</returns>
    bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, PdfTileTarget target, bool grayscale);

    /// <summary>
    /// Draws recorded page content into the caller's target buffer, leaving the pixels nothing paints transparent instead of
    /// white when asked. A backend that cannot leave them transparent draws nothing and returns <see langword="false"/>.
    /// </summary>
    /// <param name="content">The page content.</param>
    /// <param name="annotations">The optional annotation recording.</param>
    /// <param name="matrix">The page transform.</param>
    /// <param name="target">The caller-owned raster target, which is borrowed only until this call returns.</param>
    /// <param name="grayscale">Whether to convert to grayscale.</param>
    /// <param name="transparent">Whether the page starts transparent rather than white.</param>
    /// <returns>Whether the target was drawn.</returns>
    bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, PdfTileTarget target, bool grayscale, bool transparent) =>
        !transparent && DrawPage(content, annotations, matrix, target, grayscale);

    /// <summary>Draws or submits recorded page content to a caller-owned target.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="annotations">The optional annotation recording.</param>
    /// <param name="matrix">The page transform.</param>
    /// <param name="target">The target, retained by the caller until drawing and any presentation finish.</param>
    /// <param name="grayscale">Whether to convert to grayscale.</param>
    /// <returns>Whether drawing was submitted.</returns>
    bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, IPdfRenderTarget target, bool grayscale);

    /// <summary>Writes recorded page content as a scalable vector graphics document.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="annotations">The optional annotation recording.</param>
    /// <param name="width">The page width in points.</param>
    /// <param name="height">The page height in points.</param>
    /// <param name="background">Whether to paint the white of the paper behind the page.</param>
    /// <param name="output">The stream the document is written to.</param>
    /// <returns>Whether the backend can write SVG and did; a backend that cannot returns <see langword="false"/> and writes nothing.</returns>
    bool WriteSvg(IPdfRenderPicture content, IPdfRenderPicture? annotations, float width, float height, bool background, Stream output) => false;

    /// <summary>Writes recorded page content as SVG, observing cancellation on backends that support it.</summary>
    /// <param name="content">The page content.</param>
    /// <param name="annotations">The optional annotation recording.</param>
    /// <param name="width">The page width in points.</param>
    /// <param name="height">The page height in points.</param>
    /// <param name="background">Whether to paint the white of the paper behind the page.</param>
    /// <param name="output">The stream the document is written to.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>Whether the backend wrote SVG.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    bool WriteSvg(IPdfRenderPicture content, IPdfRenderPicture? annotations, float width, float height, bool background, Stream output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return WriteSvg(content, annotations, width, height, background, output);
    }

    /// <summary>Draws an image fitted to the caller's target buffer.</summary>
    /// <param name="image">The image.</param>
    /// <param name="target">The caller-owned raster target, which is borrowed only until this call returns.</param>
    /// <returns>Whether the target was drawn.</returns>
    bool DrawImage(IPdfRenderImage image, PdfTileTarget target);
}
