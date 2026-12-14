// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Navigation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks action equality and hashing across independently created action records.</summary>
public sealed class PdfActionFuzzTests
{
    /// <summary>The same target compares equal across strongly typed and boxed calls; an empty action has no target.</summary>
    [Test]
    public void ValueDeterminesEquality() =>
        Gen.String.Sample(static name =>
        {
            PdfAction first = new NamedAction(name);
            PdfAction second = new NamedAction(name);
            PdfAction other = new UriAction(name);
            PdfAction empty = default;
            return first == second && first.Equals((object)second) && first.GetHashCode() == second.GetHashCode()
                && first != other && !empty.Equals((object)first) && !first.Equals((object)name)
                && empty.GetHashCode() == 0 && !empty.HasAction && first.HasAction;
        });
}
