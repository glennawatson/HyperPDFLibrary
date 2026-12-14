// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks object parsing across read windows, including invalid headers, offsets and declared stream lengths.</summary>
public sealed class StoreParsingFuzzTests
{
    /// <summary>Number of generated window crossings.</summary>
    private const int Samples = 16;

    /// <summary>At the nesting limit an indirect parse returns null without entering another parse frame.</summary>
    [Test]
    public void DepthLimitPreservesCallerState() =>
        Gen.Byte.Sample(static prefix =>
        {
            var bytes = Encoding.ASCII.GetBytes($"{new string(' ', prefix)}1 0 obj true endobj");
            using var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new()) { Context = PdfOpenContext.Create(new()) };
            store.ParseDepthState = StoreParsing.MaxParseDepth;
            if (StoreParsing.TryParseObjectAt(store, prefix, out var id, out var result) || id.IsValid || !result.IsNull)
            {
                return false;
            }

            return store.ParseDepthState == StoreParsing.MaxParseDepth && StoreRepairs.GetDiagnostics(store).Single().Code == PdfDiagnosticCode.RecursionLimit;
        });

    /// <summary>Read windows stop at the lesser of the source length and the configured window ceiling.</summary>
    [Test]
    public void WindowLimitReportsOnlyTheConfiguredCeiling() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (prefix, exceedsLimit) =>
        {
            var available = exceedsLimit ? PdfLimits.MaxObjectWindow + 1 : prefix + 1;
            using var backing = new LengthOnlyStream((long)prefix + available);
            using var store = new PdfObjectStore(new StreamPdfByteSource(backing), true, new()) { Context = PdfOpenContext.Create(new()) };
            var limit = Math.Min(available, PdfLimits.MaxObjectWindow);
            var window = limit;
            var grew = StoreParsing.TryGrowWindow(store, prefix, ref window);
            return !grew && window == limit && StoreRepairs.GetDiagnostics(store).Length == (exceedsLimit ? 1 : 0);
        });

    /// <summary>Values and indirect objects are complete even when the closing delimiter is past the first read window.</summary>
    [Test]
    public void ObjectsCrossingWindowsAreReadInFull() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (extra, array) =>
            {
                var literal = new string('a', StoreParsing.InitialWindow + extra);
                const string Header = "1 0 obj ";
                var bytes = Encoding.ASCII.GetBytes($"{Header}({literal}) endobj");
                using var backing = new MemoryStream(bytes);
                using PdfByteSource source = array ? new MemoryPdfByteSource(bytes) : new StreamPdfByteSource(backing);
                using var store = new PdfObjectStore(source, false, new());
                return StoreParsing.TryParseObjectAt(store, 0, out var id, out var value) && id == new PdfObjectId(1, 0)
                    && Encoding.ASCII.GetString(value.AsStringBytes()) == literal
                    && StoreParsing.ParseValueAt(store, Header.Length).AsStringBytes().SequenceEqual(value.AsStringBytes())
                    && StoreParsing.ParseValueAt(store, -1).IsNull && StoreParsing.ParseValueAt(store, bytes.Length).IsNull
                    && !StoreParsing.TryParseObjectAt(store, -1, out _, out _) && !StoreParsing.TryParseObjectAt(store, bytes.Length, out _, out _);
            },
            iter: Samples);

    /// <summary>Not all sequences starting with a number are indirect object headers.</summary>
    [Test]
    public void IncompleteHeadersAreNotObjects() =>
        Gen.Byte.Sample(static value =>
        {
            foreach (var header in new[] { ". ", "1.5 0 obj", "1 . obj", "1 0 0", "1 0 endobj", "1 x obj" })
            {
                using var store = new PdfObjectStore(new MemoryPdfByteSource(Encoding.ASCII.GetBytes($"{header} {value}")), true, new());
                if (StoreParsing.TryParseObjectAt(store, 0, out _, out _))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Only the configured recovery policy may replace a wrong stream length with the distance to endstream.</summary>
    [Test]
    public void LengthRecoveryRespectsPolicy() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (number, recover) =>
        {
            var body = new string('z', number);
            var bytes = Encoding.ASCII.GetBytes($"1 0 obj << /Length -1 >> stream\r\n{body}\r\nendstream\nendobj");
            using var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new()) { Context = PdfOpenContext.Create(new() { Recovery = recover }) };
            try
            {
                return StoreParsing.TryParseObjectAt(store, 0, out _, out var value) && recover && value.AsStream()!.RawLength == number
                    && StoreRepairs.GetRepairs(store).Single().Code == PdfDiagnosticCode.BadStreamLength;
            }
            catch (PdfException ex)
            {
                return !recover && ex.Error == PdfError.Format;
            }
        });
}
