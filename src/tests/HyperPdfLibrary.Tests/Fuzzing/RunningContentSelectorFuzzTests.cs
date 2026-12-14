// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which header and footer apply when numbering restarts or first and even page settings overlap.</summary>
public sealed class RunningContentSelectorFuzzTests
{
    /// <summary>The first-page style takes precedence over an even display number. Missing even-page content falls back independently on each side.</summary>
    [Test]
    public void SelectsFirstThenEvenThenUsualContent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte, Gen.Bool).Sample(static (differentFirst, first, oddEven, hasHeader, number, hasFooter) =>
        {
            var section = new PdfSection([])
            {
                Setup = new() { DifferentFirstPage = differentFirst, DifferentOddAndEven = oddEven },
                Header = PdfRunningContent.Of(PdfParagraph.Of("standard header")),
                Footer = PdfRunningContent.Of(PdfParagraph.Of("standard footer")),
                FirstPageHeader = PdfRunningContent.Of(PdfParagraph.Of("first header")),
                FirstPageFooter = null,
                EvenPageHeader = hasHeader ? PdfRunningContent.Of(PdfParagraph.Of("even header")) : null,
                EvenPageFooter = hasFooter ? PdfRunningContent.Of(PdfParagraph.Of("even footer")) : null,
            };
            const int FollowingPage = 2;
            var sectionPage = first ? 1 : FollowingPage;
            var header = RunningContentSelector.SelectHeader(section, sectionPage, number);
            var footer = RunningContentSelector.SelectFooter(section, sectionPage, number);
            if (first && differentFirst)
            {
                return ReferenceEquals(header, section.FirstPageHeader) && footer is null;
            }

            var even = oddEven && int.IsEvenInteger(number);
            return ReferenceEquals(header, even && hasHeader ? section.EvenPageHeader : section.Header)
                && ReferenceEquals(footer, even && hasFooter ? section.EvenPageFooter : section.Footer);
        });
}
