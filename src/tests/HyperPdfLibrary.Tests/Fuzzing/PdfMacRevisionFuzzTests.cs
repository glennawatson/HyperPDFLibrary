// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signing;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each way a revision's PDF MAC can be wrong is reported with its own status and sentence.</summary>
public sealed class PdfMacRevisionFuzzTests
{
    /// <summary>The number of files sampled.</summary>
    private const int Samples = 4;

    /// <summary>The bits of /P that the standard sets in every file, including the one that makes a PDF MAC optional.</summary>
    private const int ReservedPermissions = unchecked((int)0xFFFFF0C0);

    /// <summary>The smallest object number no file has.</summary>
    private const int FirstMissingObject = 50;

    /// <summary>The largest object number sampled.</summary>
    private const int LastMissingObject = 9999;

    /// <summary>The largest wrong byte range offset.</summary>
    private const int LargestOffset = 9;

    /// <summary>The longest generated name.</summary>
    private const int NameLength = 8;

    /// <summary>The highest bit changed in a header byte.</summary>
    private const int LargestBit = 6;

    /// <summary>The furthest digit from the end of a token that is still inside its MAC.</summary>
    private const int MacDigitsChanged = 31;

    /// <summary>The sub-filter entry of the signature.</summary>
    private const string Detached = "/adbe.pkcs7.detached";

    /// <summary>The start of a byte range.</summary>
    private const string Range = "/ByteRange [0 ";

    /// <summary>The size of a table of one object.</summary>
    private const int TableSize = 2;

    /// <summary>The bytes between the header's version and the next line's first byte.</summary>
    private const int LineEnd = 2;

    /// <summary>The title of a later revision.</summary>
    private const string Title = "Later";

    /// <summary>The standalone token's location entry.</summary>
    private const string Standalone = "/MACLocation /Standalone";

    /// <summary>The attached token's location entry.</summary>
    private const string Attached = "/AuthCode << /MACLocation /AttachedToSig /SigObjRef 9 0 R >>";

    /// <summary>Gets the values that damage a file.</summary>
    private static Gen<Values> Damage =>
        Gen.Select(Gen.Int[FirstMissingObject, LastMissingObject], Gen.Int[1, LargestOffset], Gen.Char['a', 'z'].Array[1, NameLength], Gen.Int[0, LargestBit], Gen.Int[0, MacDigitsChanged])
            .Select(static (number, offset, letters, bit, digit) => new Values(number, offset, $"X{new string(letters)}", bit, digit));

    /// <summary>Gets a file that requires a PDF MAC and has a standalone one.</summary>
    private static byte[] Plain => MacPdf.Create(Required, MacToken.Sha256, true);

    /// <summary>Gets the protection that requires a PDF MAC.</summary>
    private static MacProtection Required => MacProtection.Standard(false, MacProtection.MacRequired);

    /// <summary>Gets a signed revision with its token attached to the signature.</summary>
    private static byte[] Signed => MacPdf.AddSignedRevision(Plain, Required, SigningFixtures.SecondSigner, true);

    /// <summary>A file that neither requires nor has a PDF MAC has nothing to report.</summary>
    [Test]
    public void ReportsNothingWhenNoneIsNeeded() =>
        Gen.Int.Sample(
            static bits =>
            {
                var optional = MacProtection.Standard(false, bits | ReservedPermissions);
                using var open = PdfDocumentReader.Open(MacPdf.Create(optional, MacToken.Sha256, false), AesGcmPdf.UserPassword);
                var plain = new RawPdf().Object(1, $"<< /Type /Catalog /Seen {bits} >>").Table(TableSize, "/Root 1 0 R").ToArray();
                using var unencrypted = PdfDocumentReader.Open(plain, string.Empty);
                return ReferenceEquals(PdfMacValidator.Validate(open, CancellationToken.None), PdfMacReport.NotApplicable)
                    && ReferenceEquals(PdfMacValidator.Validate(unencrypted, CancellationToken.None), PdfMacReport.NotApplicable);
            },
            iter: Samples);

    /// <summary>A revision added without a PDF MAC is missing one when it is required, and needs none when it is not.</summary>
    [Test]
    public void ReportsRevisionsWithoutAToken() =>
        Gen.Bool.Sample(
            static required =>
            {
                var protection = MacProtection.Standard(false, required ? MacProtection.MacRequired : MacProtection.MacNotRequired);
                var first = MacPdf.Create(protection, MacToken.Sha256, false);
                var file = MacPdf.AddUnsignedRevision(first, protection, Title, true);
                var report = Validate(file);
                return report.Revisions[0].Status == (required ? PdfMacStatus.Missing : PdfMacStatus.NotApplicable)
                    && report.Status == (required ? PdfMacStatus.Missing : PdfMacStatus.Valid);
            },
            iter: Samples);

    /// <summary>Every defect of a standalone token's entry is reported.</summary>
    [Test]
    public void ReportsEveryStandaloneDefect() =>
        Damage.Sample(
            static damage =>
            {
                var plain = Plain;
                var required = Required;
                var messages = new (byte[] File, string Message)[]
                {
                    (plain, PdfMacMessages.Matches),
                    (Edit(plain, Standalone, $"/SigObjRef {damage.Number} 0 R {Standalone}"), PdfMacMessages.BadLayout),
                    (Edit(plain, Range, $"/ByteRange [{damage.Offset} "), PdfMacMessages.BadLayout),
                    (Edit(plain, Range, $"{Range}{damage.Offset} "), PdfMacMessages.BadLayout),
                    (Edit(plain, "] /MACLocation", $"{damage.Number}] /MACLocation"), PdfMacMessages.BadLayout),
                    (Edit(plain, "/MAC <", $"/MA{damage.Name[1]} <"), PdfMacMessages.BadLayout),
                    (Edit(plain, "/AuthCode << /MAC <30", "/AuthCode << /MAC <3 "), PdfMacMessages.BadLayout),
                    (Edit(plain, "/AuthCode << ", $"/AuthCode {damage.Number} /Other << "), PdfMacMessages.BadLayout),
                    (Edit(plain, Standalone, $"/Former{damage.Name} /Standalone"), PdfMacMessages.BadLayout),
                    (Edit(plain, Standalone, $"/MACLocation /{damage.Name}"), PdfMacMessages.UnknownLocation),
                    (Change(plain, "%PDF-2.0", damage.Bit), PdfMacMessages.BytesChanged),
                    (ChangeToken(plain, damage.Digit), PdfMacMessages.ForToken(PdfMacTokenStatus.MacMismatch, default)),
                    (MacPdf.AddUnsignedRevision(plain, required, damage.Name, false), PdfMacMessages.Stale),
                    (MacPdf.Create(required, MacToken.Sha256, true, true), PdfMacMessages.UnexpectedSignatureDigest),
                    (WithoutSalt(required, damage.Name), PdfMacMessages.BadEncrypt),
                };
                return Array.TrueForAll(messages, static pair => Matches(pair.File, pair.Message));
            },
            iter: Samples);

    /// <summary>Every defect of a token attached to a signature is reported.</summary>
    [Test]
    public void ReportsEveryAttachedDefect() =>
        Damage.Sample(
            static damage =>
            {
                var signed = Signed;
                var messages = new (byte[] File, string Message)[]
                {
                    (signed, PdfMacMessages.Matches),
                    (Edit(signed, Attached, AttachedWith(string.Empty)), PdfMacMessages.BadLayout),
                    (Edit(signed, Attached, AttachedWith($"/SigObjRef {damage.Number} 0 R")), PdfMacMessages.BadLayout),
                    (Edit(signed, Attached, AttachedWith($"/SigObjRef 9 0 R /MAC <{damage.Number:X4}>")), PdfMacMessages.BadLayout),
                    (Edit(signed, Attached, AttachedWith($"/SigObjRef 9 0 R /ByteRange [{damage.Offset}]")), PdfMacMessages.BadLayout),
                    (Edit(signed, Attached, AttachedWith("/SigObjRef 5 0 R")), PdfMacMessages.BadLayout),
                    (Edit(signed, $"{Detached} /ByteRange", $"{Detached} /{damage.Name}"), PdfMacMessages.BadLayout),
                    (Edit(signed, $"{Detached} {Range}", $"{Detached} /ByteRange [/{damage.Name} "), PdfMacMessages.BadLayout),
                    (Edit(signed, $"{Detached} {Range}", $"{Detached} /ByteRange [{damage.Offset} "), PdfMacMessages.BadLayout),
                    ([.. signed, .. Encoding.ASCII.GetBytes(damage.Name)], PdfMacMessages.Stale),
                    (Edit(MacPdf.AddUnsignedRevision(signed, Required, damage.Name, false), "/AuthCode << /MAC <", $"{Attached} /Old << /MAC <"), PdfMacMessages.BadLayout),
                    (Change(signed, "%PDF-2.0", damage.Bit), PdfMacMessages.BytesChanged),
                    (MacPdf.AddSignedRevision(Plain, Required, SigningFixtures.SecondSigner, false), PdfMacMessages.NoSignatureMac),
                    (Edit(signed, $"{MacPdf.ContentsMarker}30", $"{MacPdf.ContentsMarker}31"), PdfMacMessages.ForToken(PdfMacTokenStatus.Malformed, default)),
                    (WithToken(static (covered, _) => Token(covered, null)), PdfMacMessages.NoSignatureDigest),
                    (WithToken((covered, _) => Token(covered, Encoding.ASCII.GetBytes(damage.Name))), PdfMacMessages.SignatureChanged),
                    (WithToken((_, _) => MacDer.Sequence(MacDer.Integer(damage.Digit))), PdfMacMessages.ForToken(PdfMacTokenStatus.Malformed, default)),
                };
                return Array.TrueForAll(messages, static pair => Matches(pair.File, pair.Message));
            },
            iter: Samples);

    /// <summary>A revision whose structure cannot be read is invalid.</summary>
    [Test]
    public void ReportsEachMessageAndSummary() =>
        Gen.Select(Gen.Enum<PdfMacTokenStatus>(), Gen.Enum<PdfMacStatus>()).Sample(static (token, status) =>
        {
            var mapped = PdfMacMessages.ForTokenStatus(token);
            var message = PdfMacMessages.ForToken(token, default);
            var report = new PdfMacReport(status, []);
            return (mapped == PdfMacStatus.Valid) == (token == PdfMacTokenStatus.Valid)
                && (message == PdfMacMessages.Matches) == (token == PdfMacTokenStatus.Valid)
                && (report.Summary.Length == 0) == (status == PdfMacStatus.NotApplicable)
                && PdfMacValidator.Worst([new(0, status, PdfMacLocation.None, message)]) == status
                && PdfMacValidator.Worst([]) == PdfMacStatus.NotApplicable;
        });

    /// <summary>Checks a file.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The report.</returns>
    private static PdfMacReport Validate(byte[] file)
    {
        using var document = PdfDocumentReader.Open(file, AesGcmPdf.UserPassword);
        return PdfMacValidator.Validate(document, CancellationToken.None);
    }

    /// <summary>Determines whether the newest revision gives a sentence.</summary>
    /// <param name="file">The file.</param>
    /// <param name="message">The sentence.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="InvalidOperationException">The revision gives another sentence.</exception>
    private static bool Matches(byte[] file, string message)
    {
        var last = Validate(file).Revisions[^1];
        return last.Message == message ? true : throw new InvalidOperationException($"Expected '{message}', got '{last.Message}'.");
    }

    /// <summary>Replaces the last occurrence of some text in a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="find">The text.</param>
    /// <param name="replacement">Its replacement.</param>
    /// <returns>The new file.</returns>
    private static byte[] Edit(byte[] file, string find, string replacement)
    {
        var text = Encoding.Latin1.GetString(file);
        var at = text.LastIndexOf(find, StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), replacement, text.AsSpan(at + find.Length)));
    }

    /// <summary>Changes one bit of a byte in the header comment, which the digest covers and nothing reads.</summary>
    /// <param name="file">The file.</param>
    /// <param name="header">The header.</param>
    /// <param name="bit">The bit.</param>
    /// <returns>The new file.</returns>
    private static byte[] Change(byte[] file, string header, int bit)
    {
        var copy = file.ToArray();
        copy[header.Length + LineEnd] ^= (byte)(1 << bit);
        return copy;
    }

    /// <summary>Changes a digit near the end of the standalone token, which is inside its MAC.</summary>
    /// <param name="file">The file.</param>
    /// <param name="fromEnd">How many digits before the last one.</param>
    /// <returns>The new file.</returns>
    private static byte[] ChangeToken(byte[] file, int fromEnd)
    {
        var copy = file.ToArray();
        var at = MacPdf.LastMacOffset(file) + MacPdf.LastMacDigits(file) - 1 - fromEnd;
        copy[at] = (byte)(copy[at] == '0' ? '1' : '0');
        return copy;
    }

    /// <summary>Builds a file whose encryption dictionary stores the salt under another name.</summary>
    /// <param name="required">The protection.</param>
    /// <param name="name">The other name.</param>
    /// <returns>The file.</returns>
    private static byte[] WithoutSalt(MacProtection required, string name) =>
        MacPdf.Create(required with { EncryptText = required.EncryptText.Replace("/KDFSalt", $"/{name}", StringComparison.Ordinal) }, MacToken.Sha256, true);

    /// <summary>Builds an attached token entry with other contents.</summary>
    /// <param name="entries">The entries after the location.</param>
    /// <returns>The entry.</returns>
    private static string AttachedWith(string entries) => $"/AuthCode << /MACLocation /AttachedToSig {entries} >>";

    /// <summary>Signs a revision with a token a test builds.</summary>
    /// <param name="attach">Builds the token.</param>
    /// <returns>The file.</returns>
    private static byte[] WithToken(Func<byte[], byte[], byte[]> attach) =>
        MacPdf.AddSignedRevision(Plain, Required, SigningFixtures.SecondSigner, true, attach);

    /// <summary>Builds a token over the covered bytes.</summary>
    /// <param name="covered">The bytes.</param>
    /// <param name="signature">What the signature digest is over, or <see langword="null"/> for none.</param>
    /// <returns>The token.</returns>
    private static byte[] Token(byte[] covered, byte[]? signature) =>
        MacToken.Build(
            Required.FileKey,
            MacProtection.Salt,
            MacToken.Sha256,
            MacToken.Hash(MacToken.Sha256, covered),
            signature is null ? null : MacToken.Hash(MacToken.Sha256, signature));

    /// <summary>The generated values that damage a file.</summary>
    /// <param name="Number">An object number no file has.</param>
    /// <param name="Offset">A byte range offset that is not zero.</param>
    /// <param name="Name">A name no dictionary uses.</param>
    /// <param name="Bit">The bit changed in a header byte.</param>
    /// <param name="Digit">The digit changed, counted from the end of the token.</param>
    private sealed record Values(int Number, int Offset, string Name, int Bit, int Digit);
}
