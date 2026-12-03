// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks reading command letters, points and arc flags from SVG path data.</summary>
public sealed class SvgNumberReaderTests
{
    /// <summary>Letters other than an exponent's are commands, and anything else is not.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether a command is read.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("M", true)]
    [Arguments("e", false)]
    [Arguments("E", false)]
    [Arguments("5", false)]
    [Arguments("", false)]
    public async Task CommandsAreRead(string text, bool expected) => await Assert.That(ReadCommand(text)).IsEqualTo(expected);

    /// <summary>A point needs two numbers.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether a point is read.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("1 2", true)]
    [Arguments("1", false)]
    [Arguments("x", false)]
    public async Task PointsNeedTwoNumbers(string text, bool expected) => await Assert.That(ReadPoint(text)).IsEqualTo(expected);

    /// <summary>An arc flag is a 0 or a 1, which may run into the next number.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The flags read, as 0 and 1, until one cannot be read.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("1 0", "10")]
    [Arguments("01", "01")]
    [Arguments("2", "")]
    [Arguments("", "")]
    public async Task FlagsAreRead(string text, string expected) => await Assert.That(ReadFlags(text)).IsEqualTo(expected);

    /// <summary>Reads a command letter.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether one was read.</returns>
    private static bool ReadCommand(string text)
    {
        var reader = new SvgNumberReader(text);
        return reader.TryReadCommand(out _);
    }

    /// <summary>Reads a point.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether one was read.</returns>
    private static bool ReadPoint(string text)
    {
        var reader = new SvgNumberReader(text);
        return reader.TryReadPoint(out _);
    }

    /// <summary>Reads flags until one cannot be read.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The flags, as 0 and 1.</returns>
    private static string ReadFlags(string text)
    {
        var reader = new SvgNumberReader(text);
        var flags = new System.Text.StringBuilder();
        while (reader.TryReadFlag(out var flag))
        {
            _ = flags.Append(flag ? '1' : '0');
        }

        return flags.ToString();
    }
}
