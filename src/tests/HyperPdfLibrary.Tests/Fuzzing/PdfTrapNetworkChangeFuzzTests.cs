// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks user-facing trap changes for every action and individual reason.</summary>
public sealed class PdfTrapNetworkChangeFuzzTests
{
    /// <summary>The message identifies the page in reader numbering or is empty when no action was taken.</summary>
    [Test]
    public void MessagesIdentifyTheAffectedPage() =>
        Gen.Byte.Sample(static index =>
        {
            var number = string.Create(CultureInfo.InvariantCulture, $"page {index + 1}");
            foreach (var action in Enum.GetValues<PdfTrapNetworkAction>())
            {
                foreach (var reason in Enum.GetValues<PdfTrapNetworkProblems>())
                {
                    var change = new PdfTrapNetworkChange(index, action, reason);
                    if (action == PdfTrapNetworkAction.None ? change.Message.Length != 0 : !change.Message.Contains(number, StringComparison.Ordinal))
                    {
                        return false;
                    }
                }
            }

            return true;
        });
}
