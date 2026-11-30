#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0
#:property IsAotCompatible=false
#:property PublishAot=false
#:include ScriptProcess.cs

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdf.Scripts;

const string LibraryNotices = "src/licenses/notices/HyperPdfLibrary.md";

const string RepositoryNotices = "LICENSE_THIRDPARTY";

const int TimeoutMinutes = 20;

var root = ScriptProcess.Root();

using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(TimeoutMinutes));

var token = cancellation.Token;

var result = await ScriptProcess.RunAsync(
    ScriptProcess.Dotnet,
    ["msbuild", "src/HyperPdfLibrary.slnx", "-restore", "-target:RefreshRepositoryThirdPartyNotices", "-verbosity:quiet", "-nologo"],
    root,
    token);

if (result != 0 || !args.Contains("--push"))
{
    return result;
}

var changed = await ScriptProcess.CaptureAsync("git", ["status", "--porcelain", "--", LibraryNotices, RepositoryNotices], root, token);

if (string.IsNullOrWhiteSpace(changed))
{
    Console.WriteLine("The notices are already current.");
    return 0;
}

var branch = (await ScriptProcess.CaptureAsync("git", ["symbolic-ref", "--short", "HEAD"], root, token)).Trim();

string[][] steps =
[
    ["add", "--", LibraryNotices, RepositoryNotices],
    [
        "-c", "user.name=github-actions[bot]", "-c", "user.email=41898282+github-actions[bot]@users.noreply.github.com",
        "commit", "-m", "chore(deps): refresh third-party notices", "--", LibraryNotices, RepositoryNotices,
    ],
    ["push", "origin", $"HEAD:{branch}"],
];

foreach (var step in steps)
{
    result = await ScriptProcess.RunAsync("git", step, root, token);
    if (result != 0)
    {
        return result;
    }
}

return 0;
