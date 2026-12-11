// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>
/// Serves the 8-bit sample rows of a decoded JPEG 2000 image as an output plan asks for them, writing the soft mask channel
/// in the data into an alpha plane as it goes.
/// </summary>
internal readonly ref struct JpxImageRows : IImageRows
{
    /// <summary>The decoded channels.</summary>
    private readonly Jpeg2000SampleRows _rows;

    /// <summary>The output plan.</summary>
    private readonly JpxImageDecoder.OutputPlan _plan;

    /// <summary>Receives each pixel's opacity when the plan has a soft mask channel; otherwise empty.</summary>
    private readonly Span<byte> _alpha;

    /// <summary>Cancels row conversion.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>Initializes a new instance of the <see cref="JpxImageRows"/> struct.</summary>
    /// <param name="rows">The decoded channels.</param>
    /// <param name="plan">The output plan.</param>
    /// <param name="alpha">The image's alpha plane when the plan has a soft mask channel; otherwise empty.</param>
    /// <param name="cancellationToken">Cancels row conversion.</param>
    internal JpxImageRows(Jpeg2000SampleRows rows, JpxImageDecoder.OutputPlan plan, Span<byte> alpha, CancellationToken cancellationToken)
    {
        _rows = rows;
        _plan = plan;
        _alpha = alpha;
        _cancellationToken = cancellationToken;
    }

    /// <inheritdoc/>
    public bool UsesBuffer => true;

    /// <inheritdoc/>
    public ReadOnlySpan<byte> GetRow(int y, Span<byte> buffer)
    {
        var width = _rows.Size.Width;
        var opacity = _alpha.IsEmpty ? [] : _alpha.Slice(y * width, width);
        var channels = _plan.Channels;
        switch (_plan.Mode)
        {
            case JpxImageDecoder.PlanMode.Indices:
            {
                _rows.CopyIndexRow(y, channels[0], buffer, _cancellationToken);
                return buffer[..width];
            }

            case JpxImageDecoder.PlanMode.LumaChroma:
            {
                var layout = new Jpeg2000LumaChromaLayout(_plan.Extended ? Jpeg2000ColorSpace.ExtendedSycc : Jpeg2000ColorSpace.Sycc, channels[0], channels[1], channels[2]);
                if (opacity.IsEmpty)
                {
                    _rows.CopyLumaChromaRowAsRedGreenBlue(y, layout, buffer, _cancellationToken);
                }
                else
                {
                    _rows.CopyLumaChromaRowAsRedGreenBlue(y, layout, buffer, _plan.Opacity, _plan.Premultiplied, opacity, _cancellationToken);
                }

                return buffer[..(width * channels.Length)];
            }

            case JpxImageDecoder.PlanMode.Lab:
            {
                var layout = new Jpeg2000CieLabLayout(channels[0], channels[1], channels[2], _plan.Lab);
                if (opacity.IsEmpty)
                {
                    _rows.CopyLabRowAsRedGreenBlue(y, in layout, buffer, _cancellationToken);
                }
                else
                {
                    _rows.CopyLabRowAsRedGreenBlue(y, in layout, buffer, _plan.Opacity, _plan.Premultiplied, opacity, _cancellationToken);
                }

                return buffer[..(width * channels.Length)];
            }

            default:
            {
                if (opacity.IsEmpty)
                {
                    _rows.CopyRow(y, channels, buffer, _cancellationToken);
                }
                else
                {
                    _rows.CopyRow(y, channels, buffer, _plan.Opacity, _plan.Premultiplied, opacity, _cancellationToken);
                }

                return buffer[..(width * channels.Length)];
            }
        }
    }
}
