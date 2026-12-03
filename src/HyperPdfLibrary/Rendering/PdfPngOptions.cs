// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Rendering;

/// <summary>How <see cref="PdfPageRenderer.RenderPng"/> draws a page as a PNG picture.</summary>
[DebuggerDisplay("PdfPngOptions: {Dpi} dpi, transparent {Transparent}")]
public sealed record PdfPngOptions
{
    /// <summary>Points in one inch.</summary>
    private const float PointsPerInch = 72F;

    /// <summary>The default resolution: the size a screen shows at 100 percent.</summary>
    private const float DefaultDpi = 96F;

    /// <summary>Gets the default options: 96 dots per inch, annotations drawn, a white page.</summary>
    public static PdfPngOptions Default { get; } = new();

    /// <summary>Gets the resolution in dots per inch; the picture is the page size in inches times this, rounded up.</summary>
    public float Dpi { get; init; } = DefaultDpi;

    /// <summary>Gets what to draw. <see cref="PdfRenderFlags.TransparentBackground"/> is added when <see cref="Transparent"/> is set.</summary>
    public PdfRenderFlags Flags { get; init; } = PdfRenderFlags.Annotations;

    /// <summary>Gets a value indicating whether the parts of the page nothing paints stay transparent instead of white.</summary>
    public bool Transparent { get; init; }

    /// <summary>Gets the turn applied to the page, in clockwise quarter turns.</summary>
    public int QuarterTurns { get; init; }

    /// <summary>Gets the renderer scale: device pixels per point.</summary>
    internal float Scale => Dpi / PointsPerInch;

    /// <summary>Gets the flags passed to the renderer.</summary>
    internal PdfRenderFlags RenderFlags => Transparent ? Flags | PdfRenderFlags.TransparentBackground : Flags;
}
