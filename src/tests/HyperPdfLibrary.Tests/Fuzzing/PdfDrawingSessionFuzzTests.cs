// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the drawing defaults a backend inherits when it supports only opaque targets.</summary>
public sealed class PdfDrawingSessionFuzzTests
{
    /// <summary>Opaque draws reach the backend. Transparent targets and SVG output are left alone.</summary>
    [Test]
    public void UnsupportedOperationsDoNotTouchTheTarget() => Gen.Bool.Sample(static grayscale => CheckDefaults(new OpaqueSession(), grayscale));

    /// <summary>Exercises the optional drawing operations through the session contract.</summary>
    /// <param name="session">The session without optional drawing support.</param>
    /// <param name="grayscale">The requested colour mode.</param>
    /// <returns>Whether the target was used only for a supported draw.</returns>
    private static bool CheckDefaults(IPdfDrawingSession session, bool grayscale)
    {
        using var picture = new PdfEmptyPicture();
        using var output = new MemoryStream();
        using var budget = FuzzInputs.Budget();
        return session.DrawPage(picture, null, Matrix3x2.Identity, default(PdfTileTarget), grayscale, false) == grayscale
            && !session.DrawPage(picture, null, Matrix3x2.Identity, default(PdfTileTarget), true, true)
            && !session.WriteSvg(picture, null, 1, 1, grayscale, output, budget.Token) && output.Length == 0 && picture.ApproximateBytesUsed == 0;
    }

    /// <summary>A backend that accepts opaque grayscale drawing and has no SVG support.</summary>
    internal sealed class OpaqueSession : IPdfDrawingSession
    {
        /// <inheritdoc/>
        public bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, PdfTileTarget target, bool grayscale) => grayscale;

        /// <inheritdoc/>
        public bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, IPdfRenderTarget target, bool grayscale) => false;

        /// <inheritdoc/>
        public bool DrawImage(IPdfRenderImage image, PdfTileTarget target) => false;
    }
}
