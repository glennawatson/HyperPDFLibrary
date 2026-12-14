// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Generation;
using HyperPdfLibrary.Tests.Fonts;
using Refit;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recoverable and permanent download errors without contacting a network endpoint.</summary>
public sealed class FontDataDownloadFuzzTests
{
    /// <summary>Status codes for which a repeated GET may succeed.</summary>
    private static readonly HttpStatusCode[] RetryStatuses =
    [
        HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout,
    ];

    /// <summary>Transport interruptions are recoverable both directly and inside HTTP body failures.</summary>
    [Test]
    public void TransportErrorClassification() => Gen.Select(Gen.Enum<HttpRequestError>(), Gen.Enum<SocketError>()).Sample(static (error, socket) =>
    {
        SocketError[] recoverable = [SocketError.ConnectionReset, SocketError.ConnectionAborted, SocketError.TimedOut, SocketError.NetworkDown,
            SocketError.NetworkUnreachable, SocketError.HostUnreachable, SocketError.TryAgain];
        var failure = new SocketException((int)socket);
        var recover = recoverable.Contains(failure.SocketErrorCode);
        foreach (var status in Enum.GetValues<HttpStatusCode>())
        {
            if (FontDataDownload.IsTransient(new HttpRequestException(null, null, status)) != RetryStatuses.Contains(status))
            {
                return false;
            }
        }

        return FontDataDownload.IsTransient(failure) == recover && FontDataDownload.IsTransient(new IOException("transport", failure)) == recover
            && FontDataDownload.IsTransient(new HttpRequestException("read", failure)) == recover && !FontDataDownload.IsTransient(new HttpRequestException())
            && FontDataDownload.IsTransient(new HttpRequestException(error)) == (error is HttpRequestError.ResponseEnded or HttpRequestError.ConnectionError)
            && FontDataDownload.IsTransient(new HttpIOException(error)) == (error == HttpRequestError.ResponseEnded)
            && !FontDataDownload.IsTransient(new IOException()) && !FontDataDownload.IsTransient(new OperationCanceledException());
    });

    /// <summary>A reset retries only while the request is active and within its attempt budget.</summary>
    /// <param name="cancellationToken">Cancels downloads.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ResetRespectsTheAttemptBudget(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(async (value, exhaust, cancel) =>
    {
        var reset = new HttpRequestException(HttpRequestError.ConnectionError);
        using var success = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([value]) };
        using var handler = new FontDownloadHandler(reset, exhaust ? reset : success, reset);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (cancel)
        {
            handler.Attempted = lifetime.Cancel;
        }

        var resources = new PdfFontResources(PdfFontDataMode.OnDemand, handler);
        try
        {
            var data = await FontDataDownload.ReadAsync(resources.Data, "test.bin", lifetime.Token);
            return !cancel && !exhaust && handler.Attempts == 1 + 1 && data.AsSpan().SequenceEqual([value]);
        }
        catch (ApiRequestException) when (cancel || exhaust)
        {
            return handler.Attempts == (cancel ? 1 : FontDataDownload.MaximumAttempts);
        }
        catch (OperationCanceledException) when (cancel)
        {
            return handler.Attempts == 1;
        }
        finally
        {
            resources.CloseDownloadClient();
        }
    });
}
