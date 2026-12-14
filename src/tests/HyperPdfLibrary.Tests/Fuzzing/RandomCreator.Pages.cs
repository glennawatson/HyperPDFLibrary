// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Writing;
using PdfTextAlignment = HyperPdfLibrary.Creation.PdfTextAlignment;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <content>Pictures, shadings, structure elements and drawing.</content>
internal sealed partial class RandomCreator
{
    /// <summary>The widest and tallest picture in pixels.</summary>
    private const int MaximumSide = 9;

    /// <summary>The bytes of a pixel with colour and alpha.</summary>
    private const int BgraBytes = 4;

    /// <summary>The bytes of a pixel without alpha.</summary>
    private const int RgbBytes = 3;

    /// <summary>The most numbers of a matrix or dash pattern, one past what a matrix has.</summary>
    private const int MostNumbers = 8;

    /// <summary>The numbers of a matrix.</summary>
    private const int MatrixNumbers = 6;

    /// <summary>The most points of a shape.</summary>
    private const int MostPoints = 6;

    /// <summary>A full turn in degrees.</summary>
    private const float FullTurn = 360F;

    /// <summary>The length of a colour profile's header.</summary>
    private const int ProfileHeader = 128;

    /// <summary>Where a profile says it is one.</summary>
    private const int ProfileSignature = 36;

    /// <summary>Where a profile says which colours it describes.</summary>
    private const int ProfileSpace = 16;

    /// <summary>The bytes of a JPEG frame header apart from its components.</summary>
    private const int FrameHeader = 8;

    /// <summary>The colours a profile claims, the last unsupported.</summary>
    private static readonly byte[][] Spaces = [[.. "GRAY"u8], [.. "RGB "u8], [.. "CMYK"u8], [.. "Lab "u8]];

    /// <summary>Structure types, standard and not.</summary>
    private static readonly string[] Types = ["Document", "Div", "P", "H1", "Table", "TR", "TH", "TD", "Figure", "Formula", "Note", "FENote", "L", "LI", "Form", "Custom", string.Empty];

    /// <summary>The roles a printed field may claim, one of them unknown.</summary>
    private static readonly string?[] Roles = [null, "rb", "cb", "pb", "tv", "lb", "xx"];

    /// <summary>The states a printed field may claim, one of them unknown.</summary>
    private static readonly string?[] States = [null, "on", "off", "neutral", "xx"];

    /// <summary>The groups of drawing call.</summary>
    private enum Group
    {
        /// <summary>Uses a resource.</summary>
        Resource = 0,

        /// <summary>Marks content.</summary>
        Marked = 1,

        /// <summary>Draws a shape.</summary>
        Shapes = 2,

        /// <summary>Changes the graphics state.</summary>
        State = 3,

        /// <summary>Draws text.</summary>
        Text = 4,
    }

    /// <summary>The calls that mark content.</summary>
    private enum Marking
    {
        /// <summary>Opens an element's content.</summary>
        Content = 0,

        /// <summary>Opens an artifact.</summary>
        Artifact = 1,

        /// <summary>Closes an artifact.</summary>
        EndArtifact = 2,

        /// <summary>Closes content.</summary>
        End = 3,

        /// <summary>Adds an annotation.</summary>
        Annotation = 4,

        /// <summary>Attaches a file.</summary>
        File = 5,
    }

    /// <summary>The shapes.</summary>
    private enum Shape
    {
        /// <summary>A rectangle shape.</summary>
        Rectangle = 0,

        /// <summary>A rounded rectangle.</summary>
        Rounded = 1,

        /// <summary>An ellipse shape.</summary>
        Ellipse = 2,

        /// <summary>A circular arc.</summary>
        Arc = 3,

        /// <summary>A pie slice.</summary>
        Pie = 4,

        /// <summary>A polygon through points.</summary>
        Polygon = 5,

        /// <summary>A polyline through points.</summary>
        Polyline = 6,

        /// <summary>A curve through points.</summary>
        Curve = 7,

        /// <summary>A closed curve.</summary>
        ClosedCurve = 8,
    }

    /// <summary>The changes of state.</summary>
    private enum State
    {
        /// <summary>Saves the state.</summary>
        Save = 0,

        /// <summary>Restores the state.</summary>
        Restore = 1,

        /// <summary>Moves and scales.</summary>
        Move = 2,

        /// <summary>Rotates and skews.</summary>
        Turn = 3,

        /// <summary>Applies a matrix.</summary>
        Matrix = 4,

        /// <summary>Clips to a shape.</summary>
        Clip = 5,
    }

    /// <summary>The resources drawn with.</summary>
    private enum Resource
    {
        /// <summary>A placed picture.</summary>
        Image = 0,

        /// <summary>A placed form.</summary>
        Form = 1,

        /// <summary>A gradient fill.</summary>
        Shading = 2,

        /// <summary>A pattern fill.</summary>
        Pattern = 3,

        /// <summary>A page background.</summary>
        Background = 4,

        /// <summary>A page watermark.</summary>
        Watermark = 5,

        /// <summary>Plain lines.</summary>
        Lines = 6,
    }

    /// <summary>Makes a structure element's description.</summary>
    /// <returns>The options.</returns>
    private PdfTagOptions MakeTagOptions()
    {
        var options = new PdfTagOptions(
            _choices.Flag() ? _choices.Pick("Alternative", string.Empty) : null,
            _choices.Uncommon() ? _choices.Pick("Actual", string.Empty) : null,
            _choices.Uncommon() ? _choices.Pick("fr", string.Empty) : null,
            _choices.Uncommon() ? _choices.Pick("Title", string.Empty) : null,
            (PdfTableScope)_choices.Next((int)PdfTableScope.Both + 1),
            _choices.Next(RgbBytes),
            _choices.Next(RgbBytes),
            _choices.Uncommon() ? (PdfNoteType)_choices.Next((int)PdfNoteType.Endnote + 1) : null);
        return new(options, _choices.Uncommon() ? (PdfListNumbering)_choices.Next((int)PdfListNumbering.Ordered + 1) : null)
        {
            PrintField = _choices.Uncommon() ? new(_choices.Pick(Roles), _choices.Pick(States), _choices.Flag() ? "Field" : null) : null,
        };
    }

    /// <summary>Adds a structure element under the root or another element.</summary>
    private void AddElement()
    {
        if (_creator.Tags is not { } tags)
        {
            return;
        }

        var parent = _elements.Count > 0 && _choices.Flag() ? _elements[_choices.Next(_elements.Count)] : tags.Root;
        var type = _choices.Pick(Types);
        _elements.Add(_choices.Flag() ? tags.AddElement(parent, type) : tags.AddElement(parent, type, MakeTagOptions()));
    }

    /// <summary>Makes pixels of a format.</summary>
    /// <returns>The picture.</returns>
    private PdfRasterImage MakeRaster()
    {
        var format = (PdfRasterFormat)_choices.Next((int)PdfRasterFormat.Bilevel1 + 1);
        var width = _choices.Between(1, MaximumSide);
        var height = _choices.Between(1, MaximumSide);
        var pixels = new byte[width * height * BgraBytes];
        var first = (byte)_choices.Next(byte.MaxValue);
        var step = _choices.Next(MaximumSide);
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = _choices.Flag() ? byte.MaxValue : (byte)(first + (i * step));
        }

        return new(format, width, height, pixels);
    }

    /// <summary>Makes the options of a picture.</summary>
    /// <returns>The options.</returns>
    private PdfImageOptions MakeImageOptions() => new()
    {
        IccColorSpace = _colorSpaces.Count > 0 && _choices.Flag() ? _colorSpaces[_choices.Next(_colorSpaces.Count)] : default,
        Jpeg2000 = _choices.Uncommon() ? new() : null,
        Interpolate = _choices.Flag(),
        AsStencil = _choices.Uncommon(),
        BilevelCoding = (PdfBilevelCoding)_choices.Next((int)PdfBilevelCoding.Group3TwoDimensional + 1),
    };

    /// <summary>Adds a colour space from a profile header, sometimes a damaged one.</summary>
    private void AddColorSpace()
    {
        var profile = new byte[_choices.Rare() ? _choices.Next(ProfileHeader) : ProfileHeader];
        if (profile.Length == ProfileHeader)
        {
            "acsp"u8.CopyTo(profile.AsSpan(ProfileSignature));
            _choices.Pick(Spaces).CopyTo(profile, ProfileSpace);
        }

        _colorSpaces.Add(PdfImageWriter.AddIccColorSpace(_creator.Sink, profile));
    }

    /// <summary>Adds a picture as a JPEG, encoded here or read from a stream.</summary>
    /// <param name="raster">The pixels.</param>
    /// <returns>The task.</returns>
    private async Task AddEncodedAsync(PdfRasterImage raster)
    {
        var sink = _creator.Sink;
        if (_choices.Flag())
        {
            var subsampling = _choices.Flag() ? JpegChromaSubsampling.Yuv420 : JpegChromaSubsampling.Yuv444;
            _images.Add(PdfImageWriter.AddRasterAsJpeg(sink, raster, new(_choices.Next(byte.MaxValue), 0), subsampling, MakeImageOptions(), _cancellationToken));
            return;
        }

        await using var stream = new MemoryStream(PdfRasterFiles.Encode(raster, PdfRasterFileFormat.Jpeg, _cancellationToken));
        _images.Add(await PdfImageWriter.AddJpegAsync(sink, stream, MakeImageOptions(), _cancellationToken));
    }

    /// <summary>Adds a picture from pixels or from a file, sometimes a damaged one.</summary>
    /// <returns>The task.</returns>
    private async Task AddImageAsync()
    {
        if (_choices.Uncommon())
        {
            AddColorSpace();
        }

        var raster = MakeRaster();
        if (_choices.Uncommon())
        {
            await AddEncodedAsync(raster);
            return;
        }

        if (_choices.Uncommon())
        {
            var jpeg = MakeJpegHeader();
            _images.Add(_choices.Flag() ? PdfImageWriter.AddJpeg(_creator.Sink, jpeg) : _creator.AddJpeg(jpeg, MakeImageOptions()));
            return;
        }

        if (_choices.Uncommon())
        {
            _images.Add(PdfImageWriter.AddRaster(_creator.Sink, raster));
            return;
        }

        if (_choices.Flag())
        {
            _images.Add(_creator.AddRaster(raster, MakeImageOptions(), _cancellationToken));
            return;
        }

        var format = (PdfRasterFileFormat)_choices.Next((int)PdfRasterFileFormat.Psd + 1);
        var file = PdfRasterFiles.Encode(raster, format, _cancellationToken);
        if (_choices.Uncommon())
        {
            file = file[.._choices.Next(file.Length)];
        }

        var image = _choices.Flag() && format == PdfRasterFileFormat.Jpeg ? _creator.AddJpeg(file, MakeImageOptions()) : _creator.AddImageFile(file, _cancellationToken);
        _images.Add(image);
    }

    /// <summary>
    /// Makes the markers of a JPEG without its picture, with any component count and with or without the Adobe marker. A
    /// JPEG is stored as it is, so only its headers are read.
    /// </summary>
    /// <returns>The bytes.</returns>
    private byte[] MakeJpegHeader()
    {
        var components = _choices.Between(1, BgraBytes);
        List<byte> bytes = [0xFF, 0xD8];
        if (_choices.Flag())
        {
            bytes.AddRange([0xFF, 0xEE, 0, 0x0E, .. "Adobe"u8, 0, 0x64, 0, 0, 0, 0, (byte)_choices.Next(RgbBytes)]);
        }

        bytes.AddRange([0xFF, 0xC0, 0, (byte)(FrameHeader + (components * RgbBytes)), 0x08, 0, MaximumSide, 0, MaximumSide, (byte)components]);
        for (var i = 0; i < components; i++)
        {
            bytes.AddRange([(byte)(i + 1), 0x11, 0]);
        }

        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>Makes the colour stops of a gradient.</summary>
    /// <returns>The stops.</returns>
    private PdfGradientStop[] MakeStops()
    {
        var stops = new PdfGradientStop[_choices.Next(MostPoints)];
        for (var i = 0; i < stops.Length; i++)
        {
            var offset = _choices.Uncommon() ? Number() : i / (float)Math.Max(1, stops.Length - 1);
            stops[i] = new(offset, _choices.Flag() ? 1F : 0F, 0F, _choices.Flag() ? 1F : Number());
        }

        return stops;
    }

    /// <summary>Makes numbers for a matrix or dash pattern.</summary>
    /// <returns>The numbers.</returns>
    private float[] MakeNumbers()
    {
        var numbers = new float[_choices.Flag() ? MatrixNumbers : _choices.Next(MostNumbers)];
        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = Number();
        }

        return numbers;
    }

    /// <summary>Adds a gradient, a pattern painted with one, or a tiling pattern.</summary>
    private void AddShading()
    {
        var sink = _creator.Sink;
        if (_choices.Flag())
        {
            var shading = _choices.Flag()
                ? PdfShadingWriter.AddAxial(sink, new(Number(), Number()), new(Number(), Number()), MakeStops(), _choices.Flag(), _choices.Flag())
                : PdfShadingWriter.AddRadial(sink, new(Number(), Number(), Number()), new(Number(), Number(), Number()), MakeStops(), _choices.Flag(), _choices.Flag());
            _shadings.Add(shading);
            return;
        }

        if (_shadings.Count > 0 && _choices.Flag())
        {
            _patterns.Add(PdfPatternWriter.AddShadingPattern(sink, _shadings[_choices.Next(_shadings.Count)], MakeNumbers()));
            return;
        }

        var cell = new PdfRectangle(0F, 0F, Number(), Number());
        _patterns.Add(PdfPatternWriter.AddTilingPattern(sink, cell, Number(), Number(), "0 0 1 1 re f"u8, new(sink), MakeNumbers()));
    }

    /// <summary>Makes a pen.</summary>
    /// <returns>The pen.</returns>
    private PdfPen MakePen() => new(_choices.Flag() ? PdfCanvasColor.Black : PdfCanvasColor.Gray(1F), Number())
    {
        Cap = (PdfLineCap)_choices.Next((int)PdfLineCap.Square + 1),
        Join = (PdfLineJoin)_choices.Next((int)PdfLineJoin.Bevel + 1),
        MiterLimit = Number(),
        Dash = _choices.Uncommon() ? MakeNumbers() : default,
        DashPhase = _choices.Uncommon() ? Number() : 0F,
    };

    /// <summary>Makes a fill and outline, either or both of which may be missing.</summary>
    /// <returns>The style.</returns>
    private PdfShapeStyle MakeShape() => new(_choices.Flag() ? PdfCanvasColor.Gray(1F) : null, _choices.Flag() ? MakePen() : null);

    /// <summary>Makes points.</summary>
    /// <returns>The points.</returns>
    private PdfPoint[] MakePoints()
    {
        var points = new PdfPoint[_choices.Next(MostPoints)];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(Number(), Number());
        }

        return points;
    }

    /// <summary>Makes a box.</summary>
    /// <returns>The box.</returns>
    private PdfCanvasBox MakeBox() => new(Number(), Number(), Number(), Number());

    /// <summary>Makes a text style.</summary>
    /// <returns>The style.</returns>
    private PdfTextStyle MakeTextStyle() => new(Font(), Number(), PdfCanvasColor.Black)
    {
        Format = new()
        {
            Alignment = (PdfTextAlignment)_choices.Next((int)PdfTextAlignment.Justify + 1),
            Vertical = (PdfVerticalAlignment)_choices.Next((int)PdfVerticalAlignment.Bottom + 1),
            Wrap = _choices.Flag(),
            LineSpacing = Number(),
            Underline = _choices.Flag(),
            Strikeout = _choices.Flag(),
        },
    };

    /// <summary>Picks a sweep or rotation.</summary>
    /// <returns>The angle in degrees.</returns>
    private float Angle() => _choices.Flag() ? FullTurn : Number();

    /// <summary>Draws a page with calls of every kind, inside and outside marked content.</summary>
    private void DrawPage()
    {
        var canvas = _creator.BeginPage(Number(), Number());
        try
        {
            var calls = _choices.Next(MaximumDrawing);
            for (var i = 0; i < calls; i++)
            {
                Draw(ref canvas);
            }

            if (_choices.Flag())
            {
                FinishPage(ref canvas);
            }
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Finishes a page, now and then twice, or overwrites the finished page with something that is not a page.</summary>
    /// <param name="canvas">The page.</param>
    private void FinishPage(ref PdfPageCanvas canvas)
    {
        var page = canvas.Finish();
        if (_choices.Rare())
        {
            _ = canvas.Finish();
        }

        if (!_choices.Rare() || !_choices.Rare())
        {
            return;
        }

        _creator.Sink.Set(page, PdfValue.Null);
        Damaged = true;
    }

    /// <summary>Makes one drawing call, leaving out one the page refuses.</summary>
    /// <param name="canvas">The page.</param>
    private void Draw(ref PdfPageCanvas canvas)
    {
        try
        {
            switch ((Group)_choices.Next((int)Group.Text + 1))
            {
                case Group.Marked:
                    {
                        DrawMarked(ref canvas);
                        break;
                    }

                case Group.Shapes:
                    {
                        DrawShape(ref canvas);
                        break;
                    }

                case Group.State:
                    {
                        ChangeState(ref canvas);
                        break;
                    }

                case Group.Text:
                    {
                        DrawText(ref canvas);
                        break;
                    }

                default:
                    {
                        DrawResource(ref canvas);
                        break;
                    }
            }
        }
        catch (ArgumentException)
        {
            // The page refused the values.
        }
        catch (InvalidOperationException)
        {
            // The call does not suit what is open on the page.
        }
    }

    /// <summary>Opens or closes marked content, or adds an annotation or file.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawMarked(ref PdfPageCanvas canvas)
    {
        switch ((Marking)_choices.Next((int)Marking.File + 1))
        {
            case Marking.Artifact:
                {
                    canvas.BeginArtifact((PdfArtifactKind)_choices.Next((int)PdfArtifactKind.Background + 1));
                    break;
                }

            case Marking.EndArtifact:
                {
                    canvas.EndArtifact();
                    break;
                }

            case Marking.End:
                {
                    canvas.EndContent();
                    break;
                }

            case Marking.Annotation:
                {
                    canvas.AddAnnotation(_creator.Sink.Add(PdfValue.FromDictionary(new(_creator.Sink.Owner, 0))));
                    break;
                }

            case Marking.File:
                {
                    _ = canvas.AddAssociatedFile(new("page.txt", "data"u8.ToArray()));
                    break;
                }

            default:
                {
                    if (_elements.Count > 0)
                    {
                        canvas.BeginContent(_elements[_choices.Next(_elements.Count)]);
                    }
                    else if (_creator.Tags is null)
                    {
                        // A page of an untagged document refuses content of any element.
                        canvas.BeginContent(new PdfTagTree(_creator.Sink).Root);
                    }

                    break;
                }
        }
    }

    /// <summary>Draws a shape.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawShape(ref PdfPageCanvas canvas)
    {
        switch ((Shape)_choices.Next((int)Shape.ClosedCurve + 1))
        {
            case Shape.Rectangle:
                {
                    canvas.DrawRectangle(MakeShape(), Number(), Number(), Number(), Number());
                    break;
                }

            case Shape.Rounded:
                {
                    canvas.DrawRoundedRectangle(MakeShape(), Number(), Number(), Number(), Number(), Number());
                    break;
                }

            case Shape.Ellipse:
                {
                    canvas.DrawEllipse(MakeShape(), Number(), Number(), Number(), Number());
                    break;
                }

            case Shape.Arc:
                {
                    canvas.DrawArc(MakePen(), Number(), Number(), Number(), Number(), Number(), Angle());
                    break;
                }

            case Shape.Pie:
                {
                    canvas.DrawPie(MakeShape(), Number(), Number(), Number(), Number(), Number(), Angle());
                    break;
                }

            default:
                {
                    DrawPath(ref canvas);
                    break;
                }
        }
    }

    /// <summary>Draws a shape through points.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawPath(ref PdfPageCanvas canvas)
    {
        switch (_choices.Next(MostPoints))
        {
            case 0:
                {
                    canvas.DrawPolygon(MakeShape(), MakePoints());
                    break;
                }

            case 1:
                {
                    canvas.DrawPolyline(MakePen(), MakePoints());
                    break;
                }

            case RgbBytes:
                {
                    canvas.DrawCurve(MakePen(), MakePoints(), Number());
                    break;
                }

            case BgraBytes:
                {
                    canvas.DrawCurve(MakePen(), MakePoints());
                    break;
                }

            default:
                {
                    canvas.DrawClosedCurve(MakeShape(), MakePoints(), Number());
                    break;
                }
        }
    }

    /// <summary>Saves, restores, transforms or clips.</summary>
    /// <param name="canvas">The page.</param>
    private void ChangeState(ref PdfPageCanvas canvas)
    {
        switch ((State)_choices.Next((int)State.Clip + 1))
        {
            case State.Save:
                {
                    canvas.SaveState();
                    break;
                }

            case State.Restore:
                {
                    canvas.RestoreState();
                    break;
                }

            case State.Move:
                {
                    canvas.Translate(Number(), Number());
                    canvas.Scale(Number(), Number());
                    break;
                }

            case State.Turn:
                {
                    canvas.Rotate(Angle());
                    canvas.Skew(Number(), Number());
                    break;
                }

            case State.Matrix:
                {
                    canvas.Transform(Number(), Number(), Number(), Number(), Number(), Number());
                    break;
                }

            default:
                {
                    Clip(ref canvas);
                    break;
                }
        }
    }

    /// <summary>Clips to a shape.</summary>
    /// <param name="canvas">The page.</param>
    private void Clip(ref PdfPageCanvas canvas)
    {
        switch (_choices.Next(BgraBytes))
        {
            case 0:
                {
                    canvas.ClipRectangle(Number(), Number(), Number(), Number());
                    break;
                }

            case 1:
                {
                    canvas.ClipRoundedRectangle(Number(), Number(), Number(), Number(), Number());
                    break;
                }

            case RgbBytes:
                {
                    canvas.ClipPolygon(MakePoints());
                    break;
                }

            default:
                {
                    canvas.ClipEllipse(Number(), Number(), Number(), Number());
                    break;
                }
        }
    }

    /// <summary>Draws text.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawText(ref PdfPageCanvas canvas)
    {
        switch (_choices.Next(BgraBytes))
        {
            case 0:
                {
                    canvas.DrawText(Font(), Number(), Number(), Number(), Text());
                    break;
                }

            case 1:
                {
                    canvas.DrawText(Font(), Number(), Color(), Number(), Number(), Text());
                    break;
                }

            case RgbBytes:
                {
                    canvas.DrawAlignedText(MakeTextStyle(), MakeBox(), Text());
                    break;
                }

            default:
                {
                    _ = canvas.DrawTextBox(MakeTextStyle(), MakeBox(), Text());
                    break;
                }
        }
    }

    /// <summary>Draws with a picture, form, shading, pattern, background, watermark or plain line.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawResource(ref PdfPageCanvas canvas)
    {
        switch ((Resource)_choices.Next((int)Resource.Lines + 1))
        {
            case Resource.Image when _images.Count > 0:
                {
                    canvas.DrawImage(_images[_choices.Next(_images.Count)], Number(), Number(), Number(), Number());
                    break;
                }

            case Resource.Form when _forms.Count > 0:
                {
                    canvas.DrawForm(_forms[_choices.Next(_forms.Count)].Form, Number(), Number(), Number(), Number(), Number(), Number());
                    break;
                }

            case Resource.Shading when _shadings.Count > 0:
                {
                    canvas.FillRectangleWithShading(_shadings[_choices.Next(_shadings.Count)], Number(), Number(), Number(), Number());
                    break;
                }

            case Resource.Pattern when _patterns.Count > 0:
                {
                    canvas.FillRectangleWithPattern(_patterns[_choices.Next(_patterns.Count)], Number(), Number(), Number(), Number());
                    break;
                }

            case Resource.Background:
                {
                    canvas.DrawBackground(new() { Color = Color(), Bands = [new(PdfPageEdge.Top, Number(), Color())] });
                    break;
                }

            case Resource.Watermark:
                {
                    var mark = _images.Count > 0 && _choices.Flag() ? PdfWatermark.FromImage(_images[0]) : PdfWatermark.FromText(_choices.Rare() ? Text() : "Draft");
                    canvas.DrawWatermark(mark with { Opacity = _choices.Flag() ? 1F : 0F, Font = _choices.Flag() ? Font() : null });
                    break;
                }

            default:
                {
                    DrawLines(ref canvas);
                    break;
                }
        }
    }

    /// <summary>Draws plain lines and rectangles.</summary>
    /// <param name="canvas">The page.</param>
    private void DrawLines(ref PdfPageCanvas canvas)
    {
        var stroke = PdfStroke.Black(Number());
        canvas.FillRectangle(Number(), Number(), Number(), Number(), Number(), Number(), Number());
        canvas.DrawLine(stroke, Number(), Number(), Number(), Number());
        canvas.StrokeRectangle(stroke, Number(), Number(), Number(), Number());
        canvas.StrokeRectangleWithDividers(stroke, Number(), Number(), Number(), Number(), MakeNumbers());
    }
}
