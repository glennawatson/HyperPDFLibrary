// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Layers;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ordering of named layers, labelled groups and consecutive child arrays.</summary>
public sealed class OptionalContentOrderFuzzTests
{
    /// <summary>Unknown groups drop out; unnamed arrays extend their parent while labelled arrays start a new group.</summary>
    [Test]
    public void BuildsAndBoundsOrderedLayerTrees() =>
        Gen.Byte.Sample(static offset =>
        {
            var id = offset + 1;
            var child = id + 1;
            PdfLayer[] layers = [new(child, "Child layer", true), new(id, "Parent layer", false)];
            var names = new LayerNames(layers, [id, child], [1, 0]);
            var parentRef = PdfValue.FromReference(new(id, 0));
            var childRef = PdfValue.FromReference(new(child, 0));
            var nested = PdfValue.FromArray(new(null, [childRef]));
            var label = PdfValue.FromArray(new(null, [PdfValue.FromString("label"u8.ToArray()), childRef]));
            var array = new PdfArray(null, [nested, parentRef, nested, nested, label, PdfValue.FromArray(new(null)), PdfValue.FromReference(new(child + 1, 0))]);
            var stack = new LayerNodeStack();
            var tree = OptionalContentOrder.Build(array, names, stack);
            if (tree is not [var leading, var parent, var group] || leading.LayerId != child || parent.LayerId != id
                || parent.Children is not [var first, var second] || first != second || !group.IsLabel || group.Name != "label" || group.Children.Single().LayerId != child)
            {
                return false;
            }

            var budget = 1;
            var limited = OptionalContentOrder.ReadLevel(array, 0, 0, names, stack, ref budget);
            budget = 1;
            var deep = OptionalContentOrder.ReadLevel(array, 0, PdfLimits.MaxNesting + 1, names, stack, ref budget);
            stack.Clear();
            return limited.Length == 0 && deep.Length == 0 && stack.Count == 0
                && OptionalContentOrder.Flat(layers).Select(static node => node.LayerId).SequenceEqual([child, id]);
        });
}
