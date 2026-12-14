// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks transfer functions on scalar and row colours with and without an ICC alternate.</summary>
public sealed class TransferColorSpaceFuzzTests
{
    /// <summary>Inverting channels does not change the space's name, initial components, or decode intervals.</summary>
    [Test]
    public void TransferFollowsInnerSpace() => Gen.Byte.Array[sizeof(uint)].Sample(static inks =>
    {
        var tables = new byte[PdfTransfer.Entries * PdfTransfer.Channels];
        for (var i = 0; i < tables.Length; i++)
        {
            tables[i] = (byte)(byte.MaxValue - (byte)i);
        }

        var profile = BlackPointCompensationTests.IccSpace(BlackPointCompensationTests.CmykProfile(), inks.Length);
        var transfer = new TransferColorSpace(profile, new(tables));
        var intent = new IccRendering(IccIntent.Perceptual, false);
        var variant = transfer.ForRendering(intent);
        var mapped = new byte[sizeof(uint)];
        var direct = new byte[sizeof(uint)];
        var actualInitial = new float[transfer.Components];
        var expectedInitial = actualInitial.ToArray();
        transfer.GetInitialColor(actualInitial);
        profile.GetInitialColor(expectedInitial);
        variant.ConvertRow(inks, mapped, 1);
        profile.ForRendering(intent).ConvertRow(inks, direct, 1);
        return transfer.Kind == profile.Kind && transfer.PaintsNothing == profile.PaintsNothing && transfer.ColorantNames == profile.ColorantNames
            && transfer.GetDefaultDecode(1).SequenceEqual(profile.GetDefaultDecode(1)) && actualInitial.SequenceEqual(expectedInitial) && !ReferenceEquals(variant, transfer)
            && ReferenceEquals(transfer, transfer.ForRendering(IccRendering.Default)) && mapped[0] == byte.MaxValue - direct[0] && mapped[1] == byte.MaxValue - direct[1]
            && mapped[sizeof(ushort)] == byte.MaxValue - direct[sizeof(ushort)] && mapped[^1] == byte.MaxValue && PdfColorSpaceFuzzTests.RowMatches(variant, inks);
    });
}
