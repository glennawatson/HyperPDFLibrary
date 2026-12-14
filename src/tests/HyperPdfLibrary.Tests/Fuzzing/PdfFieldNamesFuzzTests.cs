// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how field names and types are inherited through named and unnamed parents.</summary>
public sealed class PdfFieldNamesFuzzTests
{
    /// <summary>The name ignores anonymous nodes and keeps the innermost names if a tree exceeds the depth limit.</summary>
    [Test]
    public void QualifiedNamesAreInRootToLeafOrder() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, anonymous) =>
        {
            const int NameLimit = 32;
            const int ParentLimit = 1024;
            var count = anonymous ? ParentLimit + extra : extra;
            var root = new PdfDictionary(null);
            root.Set(KnownName.FT, PdfValue.FromName(KnownName.Tx));
            root.Set(KnownName.T, PdfValue.FromString("root"u8.ToArray()));
            var field = root;
            for (var i = 0; i < count; i++)
            {
                var child = new PdfDictionary(null);
                child.Set(KnownName.Parent, PdfValue.FromDictionary(field));
                if (!anonymous)
                {
                    child.Set(KnownName.T, PdfValue.FromString("part"u8.ToArray()));
                }

                field = child;
            }

            var leaf = new PdfDictionary(null);
            leaf.Set(KnownName.Parent, PdfValue.FromDictionary(field));
            leaf.Set(KnownName.T, PdfValue.FromString(PdfText.Encode("葉")));
            var names = new List<string>();
            if (!anonymous)
            {
                names.Add("root");
                names.AddRange(Enumerable.Repeat("part", count));
            }

            names.Add("葉");
            return PdfFieldNames.FullName(leaf) == string.Join('.', names.TakeLast(NameLimit))
                && PdfFieldNames.FieldType(leaf).IsNone == (count + 1 >= NameLimit)
                && PdfFieldNames.FullName(new(null)).Length == 0 && PdfFieldNames.FieldType(new(null)).IsNone;
        });
}
