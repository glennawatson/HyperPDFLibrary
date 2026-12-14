// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Media.U3d;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks loop detection when parents occur after their children in the file.</summary>
public sealed class U3dHierarchyFuzzTests
{
    /// <summary>The number of extra nodes that puts a scene above the stack-based search limit.</summary>
    private const int LargeScene = 64;

    /// <summary>Forward references and shared ancestors are valid; linking the last parent to the first child creates a cycle.</summary>
    [Test]
    public void DetectsCyclesIndependentlyOfSceneSize() =>
        Gen.Int[1, LargeScene].Sample(static depth =>
        {
            foreach (var count in new[] { depth, LargeScene + depth })
            {
                var builder = new U3dSceneBuilder();
                for (var index = 0; index < count; index++)
                {
                    var parent = (index + 1).ToString(CultureInfo.InvariantCulture);
                    builder.Nodes.Add(new(U3dNodeKind.Group, index.ToString(CultureInfo.InvariantCulture), [string.Empty, parent, parent], string.Empty));
                }

                U3dHierarchy.Check(builder);
                if (!builder.Build().IsComplete)
                {
                    return false;
                }

                builder.Nodes.Add(new(U3dNodeKind.Group, count.ToString(CultureInfo.InvariantCulture), ["0"], string.Empty));
                U3dHierarchy.Check(builder);
                if (builder.Build().IsComplete)
                {
                    return false;
                }
            }

            return true;
        });
}
