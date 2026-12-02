# Contributing to HyperPdfLibrary

## Where to find things

- [README](https://github.com/glennawatson/HyperPDFLibrary#readme): what the library does, with usage examples.
- [NuGet packages](https://www.nuget.org/packages/HyperPdfLibrary): [HyperPdfLibrary](https://www.nuget.org/packages/HyperPdfLibrary), [HyperPdfLibrary.Render.Managed](https://www.nuget.org/packages/HyperPdfLibrary.Render.Managed) and [HyperPdfLibrary.Render.Skia](https://www.nuget.org/packages/HyperPdfLibrary.Render.Skia).
- [Releases](https://github.com/glennawatson/HyperPDFLibrary/releases): version notes for each release.
- [Discussions](https://github.com/glennawatson/HyperPDFLibrary/discussions): questions, ideas and help with using the library.
- [Hyper PDF Viewer](https://github.com/glennawatson/HyperPDF): the viewer app built on this library.

## Report a bug or request a feature

For a bug, include the NuGet package and version, your operating system, and the smallest code sample that shows the problem. Describe what you expected and what happened. If the issue depends on a PDF, use a small sample you can share publicly. For a feature request, describe the task you want to complete and give an example of the result you need. [Open a bug report or feature request](https://github.com/glennawatson/HyperPDFLibrary/issues/new/choose).

If you suspect a security vulnerability, report it privately and share any sample PDF in the advisory thread. [Security policy](SECURITY.md).

## Build and test

Install the .NET 11 SDK and the .NET 10 runtime to build and test both target frameworks. Start in the root of your checkout.

```sh
cd src
dotnet build HyperPdfLibrary.slnx -c Release
dotnet test --project tests/HyperPdfLibrary.Tests/HyperPdfLibrary.Tests.csproj -c Release
```

Add automated tests for major new functionality. For a bug fix, add or extend a test that reproduces the reported behaviour and passes with the fix. Keep it alongside tests for the same part of the library. [Library tests](src/tests/HyperPdfLibrary.Tests).

## Submit a pull request

1. Fork the repository and create a branch from `main`.
2. Keep the change focused and follow the repository’s [editor settings](.editorconfig). If the change affects a public API, update the relevant usage example.
3. Open a pull request against `main`. Describe what changes for callers, link any related issue, and list the checks you ran. For a rendering change, a small before-and-after image can help reviewers see the difference.
