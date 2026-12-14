// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Counts what the interpreter asks a device to do and checks that every saved state, group and mark is closed.</summary>
internal class RecordingContentDevice : IPictureDevice, IType3GlyphScope
{
    /// <summary>The backend's recording device, which draws the same calls.</summary>
    private readonly IPictureDevice _inner;

    /// <summary>The groups that are open, innermost last.</summary>
    private readonly Stack<GroupInfo> _groups = [];

    /// <summary>The saves not yet restored.</summary>
    private int _saves;

    /// <summary>The marked content levels not yet ended.</summary>
    private int _marks;

    /// <summary>The Type 3 glyphs not yet ended.</summary>
    private int _glyphScopes;

    /// <summary>Initializes a new instance of the <see cref="RecordingContentDevice"/> class.</summary>
    /// <param name="inner">The backend's recording device.</param>
    /// <param name="retainsPaths">Whether the interpreter must copy paths.</param>
    /// <param name="readsImagePixels">Whether the interpreter must decode images.</param>
    internal RecordingContentDevice(IPictureDevice inner, bool retainsPaths, bool readsImagePixels)
    {
        _inner = inner;
        RetainsPaths = retainsPaths;
        ReadsImagePixels = readsImagePixels;
    }

    /// <inheritdoc/>
    public bool RetainsPaths { get; }

    /// <inheritdoc/>
    public bool ReadsImagePixels { get; }

    /// <inheritdoc/>
    public PictureWeight Weight => _inner.Weight;

    /// <summary>Gets the calls made, in order.</summary>
    internal List<string> Calls { get; } = [];

    /// <summary>Gets or sets a call that fails as a damaged object would.</summary>
    internal string? FailOn { get; set; }

    /// <summary>Gets a value indicating whether every save, group, mark and glyph scope was closed.</summary>
    internal bool IsBalanced => _saves == 0 && _groups.Count == 0 && _marks == 0 && _glyphScopes == 0;

    /// <inheritdoc/>
    public void Save()
    {
        _saves++;
        _inner.Save();
    }

    /// <inheritdoc/>
    public void Restore()
    {
        _saves--;
        _inner.Restore();
    }

    /// <inheritdoc/>
    public void Fill(PdfPath path, bool evenOdd, ref GraphicsState state)
    {
        Record(nameof(Fill));
        _inner.Fill(path, evenOdd, ref state);
    }

    /// <inheritdoc/>
    public void Stroke(PdfPath path, ref GraphicsState state)
    {
        Record(nameof(Stroke));
        _inner.Stroke(path, ref state);
    }

    /// <inheritdoc/>
    public void Clip(PdfPath path, bool evenOdd, Matrix3x2 ctm)
    {
        Record(nameof(Clip));
        _inner.Clip(path, evenOdd, ctm);
    }

    /// <inheritdoc/>
    public void DrawImage(IPdfRenderImage image, bool isMask, bool smooth, ref GraphicsState state)
    {
        Record(nameof(DrawImage));
        _inner.DrawImage(image, isMask, smooth, ref state);
    }

    /// <inheritdoc/>
    public void DrawImageArea(ref GraphicsState state) => Record(nameof(DrawImageArea));

    /// <inheritdoc/>
    public void DrawGlyph(in GlyphEvent glyph, ref GraphicsState state)
    {
        Record(nameof(DrawGlyph));
        _inner.DrawGlyph(glyph, ref state);
    }

    /// <inheritdoc/>
    public void PaintShading(PdfShading shading, ref GraphicsState state)
    {
        Record(nameof(PaintShading));
        _inner.PaintShading(shading, ref state);
    }

    /// <inheritdoc/>
    public void BeginGroup(in GroupInfo group)
    {
        Record(nameof(BeginGroup));
        _groups.Push(group);
        _inner.BeginGroup(group);
    }

    /// <inheritdoc/>
    public void EndGroup(in GroupInfo group)
    {
        if (_groups.Pop() != group)
        {
            throw new InvalidOperationException("A group was ended out of order.");
        }

        _inner.EndGroup(group);
    }

    /// <inheritdoc/>
    public void BeginMarkedContent(ReadOnlySpan<byte> tag, PdfDictionary? properties)
    {
        _marks++;
        _inner.BeginMarkedContent(tag, properties);
    }

    /// <inheritdoc/>
    public void EndMarkedContent()
    {
        _marks--;
        _inner.EndMarkedContent();
    }

    /// <inheritdoc/>
    public IPictureDevice CreatePictureDevice(PdfRect cull) => _inner.CreatePictureDevice(cull);

    /// <inheritdoc/>
    public void BeginType3Glyph(PdfFont font, int code) => _glyphScopes++;

    /// <inheritdoc/>
    public void EndType3Glyph() => _glyphScopes--;

    /// <inheritdoc/>
    public IPdfRenderPicture Finish() => _inner.Finish();

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the backend's recording device.</summary>
    /// <param name="disposing">Whether the call comes from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }
    }

    /// <summary>Notes a call, failing it when asked to.</summary>
    /// <param name="call">The call's name.</param>
    /// <exception cref="InvalidDataException">The call is the one to fail.</exception>
    private void Record(string call)
    {
        if (call == FailOn)
        {
            FailOn = null;
            throw new InvalidDataException("The object is damaged.");
        }

        Calls.Add(call);
    }
}
