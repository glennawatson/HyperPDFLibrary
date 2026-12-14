// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace HyperPdfLibrary.Security;

/// <summary>Gets a recipient certificate's private key from its provider.</summary>
internal static class CmsPrivateKeys
{
    /// <summary>Gets a private key, treating a key the provider holds but cannot use as no key.</summary>
    /// <typeparam name="T">The key type.</typeparam>
    /// <param name="certificate">The certificate.</param>
    /// <param name="read">Reads the key of the wanted type, or <see langword="null"/> when the certificate's key is of another type.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    internal static T? Usable<T>(X509Certificate2 certificate, Func<X509Certificate2, T?> read)
        where T : class
    {
        try
        {
            return read(certificate);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
