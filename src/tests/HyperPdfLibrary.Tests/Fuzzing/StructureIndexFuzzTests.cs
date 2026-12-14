// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks index construction before and after adding elements with duplicate IDs or shared dictionaries.</summary>
public sealed class StructureIndexFuzzTests
{
    /// <summary>Each lookup retains the first element that supplied its key, regardless of when dictionary lookup first took place.</summary>
    [Test]
    public void FirstElementKeepsEachKey() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.UInt).Sample(static (early, same, indirect, number) =>
        {
            var index = new StructureIndex();
            var id = number.ToString(CultureInfo.InvariantCulture);
            var objectId = indirect ? new PdfObjectId(1, 0) : default;
            var first = new PdfStructureElement(new(null), objectId, null) { ElementId = id };
            var second = new PdfStructureElement(same ? first.Dictionary : new(null), objectId, null) { ElementId = id };
            if (early && index.Find(first.Dictionary) is not null)
            {
                return false;
            }

            index.Add(first);
            index.Add(second);
            return ReferenceEquals(index.Find(second.Dictionary), same ? first : second) && ReferenceEquals(index.FindById(id), first)
                && ReferenceEquals(index.Find(objectId), indirect ? first : null);
        });
}
