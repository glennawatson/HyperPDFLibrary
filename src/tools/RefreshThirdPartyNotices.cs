#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0
#:property IsAotCompatible=false
#:property PublishAot=false
#:include ScriptProcess.cs

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Tools;

const string LibraryNotices = "src/licenses/notices/HyperPdfLibrary.md";

const string RepositoryNotices = "LICENSE_THIRDPARTY";

const string NoticesBranch = "chore/refresh-third-party-notices";

const string CommitMessage = "chore(deps): refresh third-party notices";

const string PullRequestBody = """
    ## Summary
    Refreshes the third-party notices from the packages the library restores now.

    ## Why
    A change on `main` altered the package set or versions, so the notices no longer matched.

    ## Breaking changes
    None.
    """;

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

var baseBranch = (await ScriptProcess.CaptureAsync("git", ["symbolic-ref", "--short", "HEAD"], root, token)).Trim();

// The branch ruleset blocks direct pushes, so the notices go through a pull request that merges itself once CI passes.
// Reusing one branch means a newer refresh replaces the open pull request instead of opening another.
string[][] gitSteps =
[
    ["add", "--", LibraryNotices, RepositoryNotices],
    [
        "-c", "user.name=github-actions[bot]", "-c", "user.email=41898282+github-actions[bot]@users.noreply.github.com",
        "commit", "-m", CommitMessage, "--", LibraryNotices, RepositoryNotices,
    ],
    ["push", "--force", "origin", $"HEAD:refs/heads/{NoticesBranch}"],
];

foreach (var step in gitSteps)
{
    result = await ScriptProcess.RunAsync("git", step, root, token);
    if (result != 0)
    {
        return result;
    }
}

var open = (await ScriptProcess.CaptureAsync("gh", ["pr", "list", "--head", NoticesBranch, "--base", baseBranch, "--state", "open", "--json", "number", "--jq", "length"], root, token)).Trim();

if (open == "0")
{
    result = await ScriptProcess.RunAsync(
        "gh",
        ["pr", "create", "--head", NoticesBranch, "--base", baseBranch, "--title", CommitMessage, "--body", PullRequestBody],
        root,
        token);
    if (result != 0)
    {
        return result;
    }
}

return await ScriptProcess.RunAsync("gh", ["pr", "merge", NoticesBranch, "--auto", "--squash"], root, token);
