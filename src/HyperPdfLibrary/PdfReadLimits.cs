// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary;

/// <summary>
/// The depths the library stops at when it reads a file, so that damaged or hostile files cannot exhaust memory or the
/// stack. Code that walks the trees the library hands out, such as bookmarks, structure or portfolio folders, can stop at
/// the same depths.
/// </summary>
public static class PdfReadLimits
{
    /// <summary>Gets the deepest nesting of arrays, dictionaries and the trees made of them that is read.</summary>
    public static int MaxNesting => PdfLimits.MaxNesting;

    /// <summary>Gets the deepest page tree followed.</summary>
    public static int MaxPageTreeDepth => PdfLimits.MaxPageTreeDepth;

    /// <summary>Gets the longest chain of references followed.</summary>
    public static int MaxReferenceChain => PdfLimits.MaxReferenceChain;

    /// <summary>Gets the deepest nesting of form XObjects, patterns and Type 3 glyphs drawn.</summary>
    public static int MaxDrawDepth => PdfLimits.MaxDrawDepth;
}
