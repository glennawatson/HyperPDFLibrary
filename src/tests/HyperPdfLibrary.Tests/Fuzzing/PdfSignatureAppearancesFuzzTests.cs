// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the displayed lines and the independent screen reader description of a signature.</summary>
public sealed class PdfSignatureAppearancesFuzzTests
{
    /// <summary>A custom list replaces the default lines, even when empty. A custom description is independent of that choice.</summary>
    [Test]
    public void CustomTextOverridesOnlyItsOwnOutput() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (length, showName, showReason, showLocation, showDate, custom) =>
        {
            var text = new string('猫', length);
            string[] lines = length == 0 ? [] : [text];
            var appearance = new PdfSignatureAppearance
            {
                Rectangle = new(0, 0, length, length),
                ShowName = showName,
                ShowReason = showReason,
                ShowLocation = showLocation,
                ShowDate = showDate,
                Lines = custom ? lines : null,
                Description = custom ? text : null,
            };
            var plan = new PdfSigningPlan(default, default, default, null, "approve", "office", null, text, DateTimeOffset.UnixEpoch, null, "sig", appearance);
            var actual = PdfSignatureAppearances.Lines(plan);
            var expected = new List<string>();
            if (showName && length != 0)
            {
                expected.Add($"Digitally signed by {text}");
            }

            if (showReason)
            {
                expected.Add("Reason: approve");
            }

            if (showLocation)
            {
                expected.Add("Location: office");
            }

            if (showDate)
            {
                expected.Add("Date: 1970.01.01 00:00:00 +00:00");
            }

            var description = PdfText.Decode(PdfSignatureAppearances.Describe(plan, showDate));
            var author = length == 0 ? string.Empty : $", signed by {text}";
            var automatic = $"Signature{author}, reason: approve, location: office, on 1970-01-01 00:00.";
            return appearance.IsVisible == (length != 0) && actual.SequenceEqual(custom ? lines : expected)
                && appearance.HasText == (custom ? lines.Length != 0 : showName || showReason || showLocation || showDate)
                && description == (custom && length != 0 ? text : automatic);
        });

    /// <summary>Timestamp descriptions do not identify a document signer. Certification descriptions identify the kind of signature.</summary>
    [Test]
    public void DescriptionsDistinguishTimestampAndCertification() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (timestamp, page) =>
        {
            var format = timestamp ? PdfSignatureFormat.Rfc3161 : PdfSignatureFormat.CadesDetached;
            var appearance = new PdfSignatureAppearance { PageIndex = page };
            var plan = new PdfSigningPlan(format, default, PdfMdpPermission.NoChanges, null, null, null, null, string.Empty, DateTimeOffset.UnixEpoch, null, "stamp", appearance);
            return PdfText.Decode(PdfSignatureAppearances.Describe(plan, false)) == (timestamp ? "Document timestamp, added on 1970-01-01 00:00." : "Certification signature, on 1970-01-01 00:00.");
        });
}
