// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>Makes the passwords the tests protect documents with, fresh for each run, so none is written in the source.</summary>
internal static class TestPasswords
{
    /// <summary>The random bytes in a password, each written as two hexadecimal characters.</summary>
    private const int PasswordBytes = 16;

    /// <summary>Makes a password: 32 hexadecimal characters, which fits every PDF security handler.</summary>
    /// <returns>The password.</returns>
    internal static string Create() => Convert.ToHexString(RandomNumberGenerator.GetBytes(PasswordBytes));
}
