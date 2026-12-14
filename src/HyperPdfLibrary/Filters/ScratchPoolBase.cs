// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Filters;

/// <summary>
/// The part of an element pool its owner needs without knowing the element type: pools form a chain that the owner walks
/// to empty them all, so the owner keeps no table or callback list.
/// </summary>
[DebuggerDisplay("ScratchPoolBase: next {Next}")]
public abstract class ScratchPoolBase
{
    /// <summary>Initializes a new instance of the <see cref="ScratchPoolBase"/> class; only the library's own pools derive from it.</summary>
    private protected ScratchPoolBase()
    {
    }

    /// <summary>Gets or sets the pool made before this one, or <see langword="null"/>; set before the pool is published and never changed.</summary>
    internal ScratchPoolBase? Next { get; set; }

    /// <summary>Empties a pool if the owner closed between the initial open check and publication of a returned item.</summary>
    /// <param name="owner">The owner whose close also trims every registered pool.</param>
    internal void TrimIfClosed(ScratchPools owner)
    {
        if (owner.IsClosed)
        {
            Trim();
        }
    }

    /// <summary>Releases every kept array.</summary>
    internal abstract void Trim();
}
