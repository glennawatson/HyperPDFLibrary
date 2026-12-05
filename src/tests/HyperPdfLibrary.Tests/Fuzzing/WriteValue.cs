// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Writes one value as PDF syntax.</summary>
/// <param name="output">The buffer.</param>
internal delegate void WriteValue(ref PooledBuffer output);
