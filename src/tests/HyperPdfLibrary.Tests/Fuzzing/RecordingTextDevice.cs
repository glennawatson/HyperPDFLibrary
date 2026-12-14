// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>A recording device the interpreter treats as a text collector.</summary>
/// <param name="inner">The backend's recording device.</param>
internal sealed class RecordingTextDevice(IPictureDevice inner) : RecordingContentDevice(inner, false, true), ITextObjectDevice
{
    /// <inheritdoc/>
    public void BeginTextObject() => Calls.Add(nameof(BeginTextObject));
}
