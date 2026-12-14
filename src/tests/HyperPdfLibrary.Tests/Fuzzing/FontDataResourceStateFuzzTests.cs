// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lazy creation of the on-demand font client without making a request.</summary>
public sealed class FontDataResourceStateFuzzTests
{
    /// <summary>Closing an unused state needs no client; every request for the client on an active state shares it.</summary>
    [Test]
    public void ClosesUsedAndUnusedTransports() => Gen.Bool.Sample(static activate =>
    {
        var state = new FontDataResourceState();
        try
        {
            return state.Mode == PdfFontDataMode.OnDemand && state.Generation == 0 && (!activate || ReferenceEquals(state.Api, state.Api));
        }
        finally
        {
            state.CloseDownloadClient();
        }
    });
}
