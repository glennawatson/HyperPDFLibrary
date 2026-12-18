// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Metadata;

/// <summary>One XMP property as a person reads it: a short name and its values on one line.</summary>
/// <param name="Name">The property name with its schema prefix, such as <c>dc:title</c>.</param>
/// <param name="Value">The values, joined with a semicolon and a space when the property is an array.</param>
[DebuggerDisplay("XmpListedProperty: {Name} = {Value}")]
public sealed record XmpListedProperty(string Name, string Value);
