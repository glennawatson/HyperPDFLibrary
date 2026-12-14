// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Security;

/// <summary>What makes the /Encrypt dictionary of a revision 2 to 4 file.</summary>
/// <param name="Revision">The revision: 2, 3 or 4.</param>
/// <param name="KeyLength">The key length in bytes.</param>
/// <param name="EncryptMetadata">Whether metadata is encrypted.</param>
/// <param name="UserPassword">The user password.</param>
/// <param name="OwnerPassword">The owner password.</param>
/// <param name="FirstId">The first part of the file id.</param>
internal sealed record LegacySecrets(int Revision, int KeyLength, bool EncryptMetadata, string UserPassword, string OwnerPassword, byte[] FirstId);
