// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Forms.Scripting;

/// <summary>
/// The words a form script's checks use when they refuse a value or skip a script, as composite format strings. An app that
/// shows them in another language makes its own and returns it from <see cref="IFormScriptHost.Messages"/>.
/// </summary>
/// <param name="Between">The refusal for a value outside a lower and an upper limit; <c>{0}</c> is the lower limit and <c>{1}</c> the upper.</param>
/// <param name="AtLeast">The refusal for a value below a lower limit; <c>{0}</c> is the limit.</param>
/// <param name="AtMost">The refusal for a value above an upper limit; <c>{0}</c> is the limit.</param>
/// <param name="Skipped">The note when a script is skipped because it goes beyond the sandbox; <c>{0}</c> is the reason.</param>
/// <param name="Refused">The refusal when a script rejects a value without saying why.</param>
[DebuggerDisplay("FormScriptMessages: {Refused}")]
public sealed record FormScriptMessages(string Between, string AtLeast, string AtMost, string Skipped, string Refused)
{
    /// <summary>Gets the messages in English.</summary>
    public static FormScriptMessages English { get; } = new(
        "The value must be between {0} and {1}.",
        "The value must be at least {0}.",
        "The value must be at most {0}.",
        "A script in this form was skipped. {0}",
        "The form does not accept that value.");
}
