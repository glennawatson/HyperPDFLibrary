// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>Finds cross-references that show each other's text, whose text can never settle.</summary>
internal static class ReferenceCycles
{
    /// <summary>Reports every target that shows, through text references, its own text.</summary>
    /// <param name="env">The layout of the pass.</param>
    internal static void Check(LayoutEnv env)
    {
        var graph = env.Shared.TextReferences;
        if (graph.Count == 0)
        {
            return;
        }

        var done = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();
        var onPath = new HashSet<string>(StringComparer.Ordinal);
        foreach (var start in graph.Keys)
        {
            Visit(env, graph, start, done, path, onPath);
        }
    }

    /// <summary>Walks the references from one target.</summary>
    /// <param name="env">The layout, for reporting.</param>
    /// <param name="graph">The targets each target's text refers to.</param>
    /// <param name="name">The target.</param>
    /// <param name="done">The targets already walked.</param>
    /// <param name="path">The targets on the walk so far.</param>
    /// <param name="onPath">The same, for lookups.</param>
    private static void Visit(LayoutEnv env, Dictionary<string, List<string>> graph, string name, HashSet<string> done, List<string> path, HashSet<string> onPath)
    {
        if (onPath.Contains(name))
        {
            var start = path.IndexOf(name);
            var cycle = $"{string.Join(" -> ", path.GetRange(start, path.Count - start))} -> {name}";
            env.Report(PdfComposeIssue.ReferenceCycle, PdfComposeSeverity.Error, $"Cross-references show each other's text in a loop ({cycle}), so their text cannot be settled.", name, 0);
            return;
        }

        if (!done.Add(name) || !graph.TryGetValue(name, out var targets))
        {
            return;
        }

        path.Add(name);
        _ = onPath.Add(name);
        foreach (var target in targets)
        {
            Visit(env, graph, target, done, path, onPath);
        }

        path.RemoveAt(path.Count - 1);
        _ = onPath.Remove(name);
    }
}
