// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the information carried by an associated file and its copies.</summary>
public sealed class PdfAssociatedFileFuzzTests
{
    /// <summary>Copying a file preserves its owner, embedding and metadata without copying the stream.</summary>
    [Test]
    public void CopyPreservesAssociation() =>
        Gen.Select(Gen.Enum<PdfAssociatedOwner>(), Gen.Enum<PdfFileRelationship>(), Gen.Int, Gen.String, FuzzInputs.Bytes)
            .Sample(static (owner, relationship, page, name, bytes) =>
            {
                var dictionary = new PdfDictionary(null);
                var data = bytes.Length == 0 ? null : new PdfStream(dictionary, bytes);
                int? index = owner == PdfAssociatedOwner.Document ? null : page;
                var description = string.IsNullOrEmpty(name) ? null : name;
                var mime = data is null ? null : "application/octet-stream";
                var original = new PdfAssociatedFile(owner, index, relationship.ToString(), name, description, mime, data, dictionary);
                var copy = original with { };
                var (copiedOwner, copiedPage, copiedRelationship, copiedName, copiedDescription, copiedMime, copiedData, specification) = copy;
                return original == copy && original.GetHashCode() == copy.GetHashCode()
                    && copiedOwner == owner && copiedPage == index && copiedRelationship == relationship.ToString()
                    && copiedName == name && copiedDescription == description && copiedMime == mime
                    && ReferenceEquals(copiedData, data) && ReferenceEquals(specification, dictionary);
            });
}
