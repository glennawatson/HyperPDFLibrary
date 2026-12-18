// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Measures a committed edit on a document with no subscriber to <see cref="PdfDocument.Changed"/> and on one with a subscriber.</summary>
public class HyperPdfDocumentChangedBenchmarks
{
    /// <summary>The document nobody subscribed to.</summary>
    private PdfDocument? _plain;

    /// <summary>The document one subscriber counts changes on.</summary>
    private PdfDocument? _watched;

    /// <summary>The bookmark the edits open and close on the plain document.</summary>
    private PdfObjectId _plainBookmark;

    /// <summary>The bookmark the edits open and close on the watched document.</summary>
    private PdfObjectId _watchedBookmark;

    /// <summary>The state the next edit sets on the plain document.</summary>
    private bool _plainOpen;

    /// <summary>The state the next edit sets on the watched document.</summary>
    private bool _watchedOpen;

    /// <summary>The changes the subscriber has seen.</summary>
    private int _seen;

    /// <summary>Opens both documents and subscribes to one of them.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var bytes = TestPdf.Create(1);
        _plain = PdfDocumentReader.Open(bytes, null);
        _watched = PdfDocumentReader.Open(bytes, null);
        _plainBookmark = PdfDocumentNavigation.GetOutline(_plain)[0].Id;
        _watchedBookmark = PdfDocumentNavigation.GetOutline(_watched)[0].Id;
        _watched.Changed += (_, _) => _seen++;
    }

    /// <summary>Closes both documents.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _plain?.Dispose();
        _watched?.Dispose();
    }

    /// <summary>Commits an edit when nobody listens.</summary>
    /// <returns>The state set.</returns>
    [Benchmark(Baseline = true)]
    public bool EditWithoutSubscriber()
    {
        _plainOpen = !_plainOpen;
        PdfDocumentOutlineEditing.SetBookmarkOpen(_plain!, _plainBookmark, _plainOpen);
        return _plainOpen;
    }

    /// <summary>Commits an edit and tells one subscriber.</summary>
    /// <returns>The changes the subscriber has seen.</returns>
    [Benchmark]
    public int EditWithSubscriber()
    {
        _watchedOpen = !_watchedOpen;
        PdfDocumentOutlineEditing.SetBookmarkOpen(_watched!, _watchedBookmark, _watchedOpen);
        return _seen;
    }
}
