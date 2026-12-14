// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>How a lab page is interpreted: the viewer settings and the device.</summary>
/// <param name="Name">What the run is checking, shown when it fails.</param>
internal sealed record ContentLabOptions(string Name)
{
    /// <summary>Gets the hidden colorants.</summary>
    internal string[] Hidden { get; init; } = [];

    /// <summary>Gets the ink previewed alone, or null.</summary>
    internal string? Proof { get; init; }

    /// <summary>Gets a value indicating whether image overprint is simulated.</summary>
    internal bool SimulateOverprint { get; init; }

    /// <summary>Gets a value indicating whether images are averaged down to the display size.</summary>
    internal bool AreaReduction { get; init; } = true;

    /// <summary>Gets a value indicating whether print usage decides optional content.</summary>
    internal bool Printing { get; init; }

    /// <summary>Gets the zoom class.</summary>
    internal int ZoomClass { get; init; } = -1;

    /// <summary>Gets the device scale images are selected for.</summary>
    internal float ImageScale { get; init; } = float.PositiveInfinity;

    /// <summary>Gets a value indicating whether colorants are collected.</summary>
    internal bool Collect { get; init; }

    /// <summary>Gets a value indicating whether the colorant collector is also the device.</summary>
    internal bool CollectorDevice { get; init; }

    /// <summary>Gets a value indicating whether the device collects text.</summary>
    internal bool Text { get; init; }

    /// <summary>Gets a value indicating whether the device decodes images.</summary>
    internal bool ReadsPixels { get; init; } = true;

    /// <summary>Gets a value indicating whether the device keeps paths.</summary>
    internal bool RetainsPaths { get; init; } = true;

    /// <summary>Gets the nesting depth already in use.</summary>
    internal int Depth { get; init; }

    /// <summary>Gets a value indicating whether device colours convert through an output intent.</summary>
    internal bool OutputIntent { get; init; }

    /// <summary>Gets the device call that fails once, or null.</summary>
    internal string? FailOn { get; init; }
}
