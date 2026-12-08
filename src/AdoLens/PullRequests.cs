using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdoLens;

/// <summary>Pull requests: lists, one PR with reviewers, policies, work items and human comment threads, and actions.</summary>
public static partial class PullRequestQueries
{
    public static readonly string[] Actions = ["create", "update", "comment", "reply", "resolve", "vote", "tag", "publish", "autocomplete", "cancel_autocomplete", "complete", "abandon"];

    /// <summary>The people of "a; b" as reviewers, required ones marked.</summary>
    static async Task<List<(Person Who, bool Required)>> ReviewersAsync(Session session, string? optional, string? required, CancellationToken ct)
    {
        var list = new List<(Person, bool)>();
        foreach (var (names, isRequired) in new[] { (required, true), (optional, false) })
            foreach (var r in (names ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var who = await session.People.ResolveAsync(r, ct);
                if (!list.Any(x => x.Item1.Id == who.Id)) list.Add((who, isRequired));
            }
        return list;
    }

    static readonly Dictionary<string, int> Votes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["approve"] = 10, ["suggestions"] = 5, ["reset"] = 0, ["wait"] = -5, ["reject"] = -10,
    };

    static string VoteText(int vote) => vote switch
    {
        10 => "approved", 5 => "approved with suggestions", -5 => "waiting for author", -10 => "rejected", _ => "no vote",
    };

    static string Ago(string? iso)
    {
        if (!DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var d)) return "";
        var span = DateTime.UtcNow - d;
        return span.TotalDays >= 1 ? $"{(int)span.TotalDays}d" : span.TotalHours >= 1 ? $"{(int)span.TotalHours}h" : $"{Math.Max(1, (int)span.TotalMinutes)}m";
    }

    static string Line(JsonElement pr)
    {
        var votes = Json.Arr(pr, "reviewers").GroupBy(r => r.TryGetProperty("vote", out var v) ? v.GetInt32() : 0)
            .OrderByDescending(g => g.Key).Select(g => $"{g.Count()} {VoteText(g.Key)}");
        var flags = new List<string>();
        if (Json.Bool(pr, "isDraft")) flags.Add("draft");
        if (Json.Str(pr, "mergeStatus") is "conflicts" or "failure") flags.Add(Json.Str(pr, "mergeStatus")!);
        return $"PR {pr.GetProperty("pullRequestId").GetInt32()} [{Json.Str(Json.Obj(pr, "repository"), "name")}] {Json.Str(pr, "title")}: " +
               $"{Code.Short(Json.Str(pr, "targetRefName"))} <- {Code.Short(Json.Str(pr, "sourceRefName"))} " +
               $"({Json.Str(Json.Obj(pr, "createdBy"), "displayName")}, {Ago(Json.Str(pr, "creationDate"))})" +
               (votes.Any() ? $"; {string.Join(", ", votes)}" : "") + (flags.Count > 0 ? $"; {string.Join(", ", flags)}" : "") + Tags(pr);
    }

    public static async Task<string> ListAsync(Lens lens, string? connection, string? project, string? list, CancellationToken ct = default)
    {
        // Several projects in the connection and none named: ask each one.
        if (project is null && lens.For(connection).SearchProjects(null) is { Count: > 1 } projects)
            return await ProjectFanOut.EachAsync(projects, p => ListAsync(lens, connection, p, list, ct));
        var session = lens.For(connection);
        var name = session.CodeProject(project);
        var (me, meName) = await new Boards(session).MeAsync(ct);
        var all = await session.Client.GetListAsync($"{AdoClient.Scope(name)}_apis/git/pullrequests?searchCriteria.status=active&$top=200", ct);
        var which = (list ?? "review").Trim().ToLowerInvariant();
        var review = all.Where(pr => Json.Arr(pr, "reviewers").Any(r => Json.Str(r, "id") == me && (!r.TryGetProperty("vote", out var v) || v.GetInt32() == 0)) && !Json.Bool(pr, "isDraft")).ToList();
        var mine = all.Where(pr => Json.Str(Json.Obj(pr, "createdBy"), "id") == me).ToList();
        var sb = new StringBuilder($"{meName} - active pull requests in {name}:\n");
        void Section(string title, List<JsonElement> prs, int max)
        {
            sb.AppendLine($"{title} ({prs.Count}){(prs.Count == 0 ? ": none" : ":")}");
            foreach (var pr in prs.Take(max)) sb.AppendLine("  " + Line(pr));
            if (prs.Count > max) sb.AppendLine($"  … {prs.Count - max} more");
        }
        Section("waiting for your review", review, 20);
        Section("yours", mine, 20);
        if (which == "active") Section("all active", all.Except(review).Except(mine).ToList(), 40);
        else sb.Append($"{all.Count} active in total; list=active shows all.");
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Pull requests completed into a branch (all repositories of the project, or one), newest first, optionally since a
    /// date, each with its work items: "what went into staging this week".
    /// </summary>
    public static async Task<string> MergedAsync(Lens lens, string? connection, string? project, string branch, string? repo, string? since, int top,
        CancellationToken ct = default)
    {
        // Several projects in the connection and none named: ask each one.
        if (project is null && lens.For(connection).SearchProjects(null) is { Count: > 1 } projects)
            return await ProjectFanOut.EachAsync(projects, p => MergedAsync(lens, connection, p, branch, repo, since, top, ct));
        var session = lens.For(connection);
        var name = session.CodeProject(project);
        var target = branch.StartsWith("refs/", StringComparison.Ordinal) ? branch : "refs/heads/" + branch.Trim();
        var from = since is null ? (DateTime?)null : Formatting.ParseSince(since);
        top = Math.Clamp(top, 1, 200);
        var repoFilter = repo is null ? "" : $"&searchCriteria.repositoryId={(await session.Code.RepoAsync(repo, name, ct)).Id}";
        // The API returns completed PRs newest first; read enough to cover the period, then cut.
        var list = await session.Client.GetListAsync(
            $"{AdoClient.Scope(name)}_apis/git/pullrequests?searchCriteria.status=completed&searchCriteria.targetRefName={Uri.EscapeDataString(target)}{repoFilter}&$top={(from is null ? top : 500)}", ct);
        static DateTime? Closed(JsonElement pr) =>
            DateTime.TryParse(Json.Str(pr, "closedDate"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d) ? d : null;
        var prs = list.Where(pr => from is null || Closed(pr) >= from).OrderByDescending(Closed).Take(top).ToList();
        var label = $"{Code.Short(target)}{(repo is null ? "" : $" ({repo})")}";
        if (prs.Count == 0) return $"no pull requests completed into {label} in {name}{(from is null ? "" : $" since {Since(from.Value)}")}";

        var items = await Task.WhenAll(prs.Select(async pr =>
        {
            try
            {
                var linked = await session.Client.GetListAsync($"_apis/git/repositories/{Json.Str(Json.Obj(pr, "repository"), "id")}/pullRequests/{pr.GetProperty("pullRequestId").GetInt32()}/workitems", ct);
                return linked.Select(w => int.TryParse(Json.Str(w, "id"), out var i) ? i : 0).Where(i => i > 0).ToList();
            }
            catch (AdoApiException) { return []; }
        }));
        var ids = items.SelectMany(x => x).Distinct().ToList();
        // Type, state and tags with each work item: enough for a table without asking for every item again.
        var heads = ids.Count == 0 ? [] : (await session.Work.GetAsync(ids, relations: false, ["System.Id", "System.WorkItemType", "System.State", "System.Title", "System.Tags"], ct))
            .ToDictionary(WorkItems.Id, w => $"#{WorkItems.Id(w)} {WorkItems.Field(w, "System.WorkItemType")} {Formatting.Collapse(WorkItems.Field(w, "System.Title") ?? "", 50)} ({WorkItems.Field(w, "System.State")})" +
                (WorkItems.Field(w, "System.Tags") is { Length: > 0 } tags ? $" [tags: {tags}]" : ""));
        var sb = new StringBuilder($"{prs.Count} pull request(s) completed into {label} in {name}{(from is null ? "" : $" since {Since(from.Value)}")}, newest first:\n");
        for (var i = 0; i < prs.Count; i++)
        {
            var pr = prs[i];
            var wi = items[i].Where(heads.ContainsKey).Select(x => heads[x]).ToList();
            sb.AppendLine($"- PR {pr.GetProperty("pullRequestId").GetInt32()} {Closed(pr):yyyy-MM-dd} {Json.Str(Json.Obj(pr, "repository"), "name")}: " +
                          $"{Formatting.Collapse(Json.Str(pr, "title") ?? "", 70)} ({Json.Str(Json.Obj(pr, "createdBy"), "displayName")}, from {Formatting.Collapse(Code.Short(Json.Str(pr, "sourceRefName")) ?? "", 40)})" +
                          Tags(pr) + (wi.Count > 0 ? " -> " + string.Join("; ", wi) : " - no work item"));
        }
        if (list.Count >= (from is null ? top : 500) && prs.Count == top) sb.Append($"(top={top}; more with a higher top or a later since)");
        return sb.ToString().TrimEnd();
    }

    /// <summary>The local day, with the time when one was given ("2026-10-15 14:30").</summary>
    static string Since(DateTime utc)
    {
        var local = utc.ToLocalTime();
        return local.TimeOfDay == TimeSpan.Zero ? local.ToString("yyyy-MM-dd") : local.ToString("yyyy-MM-dd HH:mm");
    }

    internal static async Task<JsonElement> GetAsync(Session session, string? repo, int id, CancellationToken ct)
    {
        var repoId = repo is null ? null : (await session.Code.RepoAsync(repo, session.CodeProject(null), ct)).Id;
        return await session.Client.GetAsync(repoId is null ? $"_apis/git/pullrequests/{id}" : $"_apis/git/repositories/{repoId}/pullrequests/{id}", ct);
    }

    /// <summary>Threads people wrote (not the system's notes about votes and pushes, nor conflict resolution records).</summary>
    static List<JsonElement> HumanThreads(List<JsonElement> threads) =>
        threads.Where(t => !Json.Bool(t, "isDeleted") && Json.Arr(t, "comments").Any(c => Json.Str(c, "commentType") == "text"
            && !(Json.Str(c, "content") ?? "").StartsWith("Submitted conflict resolution", StringComparison.Ordinal))).ToList();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex MarkdownLink();

    static string Plain(string? markdown) => Formatting.Collapse(MarkdownLink().Replace(markdown ?? "", "$1"), 200);

    public static async Task<string> ShowAsync(Lens lens, string? connection, int id, string? repo, string? detail, CancellationToken ct = default)
    {
        var session = lens.For(connection);
        var client = session.Client;
        var pr = await GetAsync(session, repo, id, ct);
        var repoEl = Json.Obj(pr, "repository");
        var repoId = Json.Str(repoEl, "id")!;
        var project = Json.Str(Json.Obj(repoEl, "project"), "name") ?? session.CodeProject(null);
        var projectId = Json.Str(Json.Obj(repoEl, "project"), "id");
        var baseUrl = $"_apis/git/repositories/{repoId}/pullRequests/{id}";

        var threadsTask = client.GetListAsync(baseUrl + "/threads", ct);
        var workTask = client.GetListAsync(baseUrl + "/workitems", ct);
        var policyTask = projectId is null ? Task.FromResult(new List<JsonElement>())
            : TryList(() => client.GetListAsync($"{AdoClient.Scope(project)}_apis/policy/evaluations?artifactId=vstfs:///CodeReview/CodeReviewId/{projectId}/{id}&api-version=7.1-preview.1", ct));

        var sb = new StringBuilder();
        sb.AppendLine($"PR {id} [{Json.Str(repoEl, "name")}] {Json.Str(pr, "title")}");
        sb.AppendLine($"{Json.Str(pr, "status")}{(Json.Bool(pr, "isDraft") ? ", draft" : "")}: {Code.Short(Json.Str(pr, "targetRefName"))} <- {Code.Short(Json.Str(pr, "sourceRefName"))}, " +
                      $"by {Json.Str(Json.Obj(pr, "createdBy"), "displayName")} {Ago(Json.Str(pr, "creationDate"))} ago, merge {Json.Str(pr, "mergeStatus") ?? "?"}");
        if (Json.Str(pr, "mergeStatus") == "conflicts") sb.AppendLine($"merge conflicts: ado_pr id={id} conflict=all lists them");
        sb.AppendLine($"https://dev.azure.com/{session.Config.Organization}/{Uri.EscapeDataString(project)}/_git/{Uri.EscapeDataString(Json.Str(repoEl, "name") ?? "")}/pullrequest/{id}");
        var description = Json.Str(pr, "description") ?? "";
        if (description.Length > 0) sb.AppendLine("description:").AppendLine(description.Length > 1500 && detail != "full" ? description[..1500] + "…" : description.TrimEnd());

        var reviewers = Json.Arr(pr, "reviewers").ToList();
        if (reviewers.Count > 0)
            sb.AppendLine("reviewers: " + string.Join("; ", reviewers.Select(r => $"{Json.Str(r, "displayName")} {VoteText(r.TryGetProperty("vote", out var v) ? v.GetInt32() : 0)}{(Json.Bool(r, "isRequired") ? " (required)" : "")}")));
        var policies = await policyTask;
        if (policies.Count > 0)
            sb.AppendLine("checks: " + string.Join("; ", policies.Select(p => $"{Json.Str(Json.Obj(Json.Obj(p, "configuration"), "type"), "displayName")} {Json.Str(p, "status")}")));
        var workIds = (await workTask).Select(w => int.TryParse(Json.Str(w, "id"), out var i) ? i : 0).Where(i => i > 0).ToList();
        if (workIds.Count > 0)
        {
            var items = await session.Work.GetAsync(workIds, relations: false, ["System.Id", "System.WorkItemType", "System.State", "System.Title", "System.TeamProject"], ct);
            sb.AppendLine("work items: " + string.Join("; ", items.Select(WorkItemFormat.Header)));
        }
        else sb.AppendLine("work items: none linked");

        var threads = HumanThreads(await threadsTask);
        var open = threads.Where(t => Json.Str(t, "status") is "active" or "pending").ToList();
        sb.AppendLine($"comments: {open.Count} open thread(s), {threads.Count - open.Count} resolved");
        foreach (var t in (detail == "full" ? threads : open).Take(detail == "full" ? 200 : 20))
        {
            var ctx = Json.Obj(t, "threadContext");
            var where = Json.Str(ctx, "filePath") is { } path
                ? $"{(AotDiff.IsAot(path) ? AotDiff.ObjectName(path) : path[(path.LastIndexOf('/') + 1)..])}" +
                  (Json.Obj(Json.Obj(ctx, "rightFileStart"), "line") is { ValueKind: JsonValueKind.Number } line ? $":{line.GetInt32()}" : "")
                : "general";
            var comments = Json.Arr(t, "comments").Where(c => Json.Str(c, "commentType") == "text").ToList();
            var first = comments[0];
            sb.AppendLine($"- thread {t.GetProperty("id").GetInt32()} [{Json.Str(t, "status")}] {where} - {Json.Str(Json.Obj(first, "author"), "displayName")}: " +
                          $"{Plain(Json.Str(first, "content"))}{(comments.Count > 1 ? $" ({comments.Count - 1} repl{(comments.Count == 2 ? "y" : "ies")}, last: {Plain(Json.Str(comments[^1], "content"))})" : "")}");
        }
        sb.Append($"ado_changes change=\"PR {id}\" lists the files and diffs.");
        return sb.ToString();
    }

    static async Task<List<JsonElement>> TryList(Func<Task<List<JsonElement>>> f)
    {
        try { return await f(); }
        catch (AdoApiException) { return []; }
    }

    [GeneratedRegex(@"@\[(?<name>[^\]]+)\]")]
    private static partial Regex Mention();

    /// <summary>"@[name]" in PR markdown becomes "@&lt;id&gt;", which notifies the person.</summary>
    internal static async Task<string> MentionsAsync(Identities people, string text, CancellationToken ct)
    {
        var result = text;
        foreach (Match m in Mention().Matches(text))
            result = result.Replace(m.Value, $"@<{(await people.ResolveAsync(m.Groups["name"].Value, ct)).Id}>");
        return result;
    }

    public sealed record PrAction
    {
        public required string Action { get; init; }
        public int? Id { get; init; }
        public string? Repo { get; init; }
        public string? Text { get; init; }
        public int? Thread { get; init; }
        public string? File { get; init; }
        public int? Line { get; init; }
        public string? RequiredReviewers { get; init; }
        public string? Vote { get; init; }
        public string? Status { get; init; }
        public string? Source { get; init; }
        public string? Target { get; init; }
        public string? Title { get; init; }
        public string? WorkItems { get; init; }
        public string? Reviewers { get; init; }
        public bool Draft { get; init; }
        public bool DeleteSourceBranch { get; init; }
        public string? MergeStrategy { get; init; }
        /// <summary>"a; b" adds, "-c" removes (pull request labels).</summary>
        public string? Tags { get; init; }
    }

    /// <summary>The active labels (tags) of a pull request as "[tags: a; b]", or "".</summary>
    internal static string Tags(JsonElement pr)
    {
        var names = Json.Arr(pr, "labels").Where(l => !l.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False)
            .Select(l => Json.Str(l, "name")).Where(n => !string.IsNullOrEmpty(n)).ToList();
        return names.Count == 0 ? "" : $" [tags: {string.Join("; ", names)}]";
    }

    /// <summary>Adds and removes labels: "a; b" adds, "-c" removes; returns the labels after the change.</summary>
    static async Task<List<string>> SetTagsAsync(AdoClient client, string baseUrl, string tags, CancellationToken ct)
    {
        foreach (var t in tags.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (t.StartsWith('-'))
            {
                try { await client.SendAsync(HttpMethod.Delete, $"{baseUrl}/labels/{Uri.EscapeDataString(t[1..].Trim())}", null, null, ct); }
                catch (AdoApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound) { }
            }
            else await client.PostAsync($"{baseUrl}/labels", new { name = t.TrimStart('+').Trim() }, ct);
        }
        return (await client.GetListAsync($"{baseUrl}/labels", ct)).Where(l => !l.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False)
            .Select(l => Json.Str(l, "name")).Where(n => n is not null).Select(n => n!).ToList();
    }

    public static async Task<string> ActAsync(Lens lens, string? connection, PrAction a, CancellationToken ct = default)
    {
        var action = a.Action.Trim().ToLowerInvariant();
        if (!Actions.Contains(action)) throw new ArgumentException($"action is one of: {string.Join(", ", Actions)}");
        var session = lens.For(connection);
        var client = session.Client;

        if (action == "create")
        {
            if (a.Repo is null || a.Source is null || a.Target is null || string.IsNullOrWhiteSpace(a.Title))
                throw new ArgumentException("create needs repo, source, target and title");
            var repo = await session.Code.RepoAsync(a.Repo, session.CodeProject(null), ct);
            var reviewers = (await ReviewersAsync(session, a.Reviewers, a.RequiredReviewers, ct)).Select(r => (object)new { id = r.Who.Id, isRequired = r.Required }).ToList();
            var body = new Dictionary<string, object?>
            {
                ["sourceRefName"] = "refs/heads/" + a.Source.Replace("refs/heads/", ""),
                ["targetRefName"] = "refs/heads/" + a.Target.Replace("refs/heads/", ""),
                ["title"] = a.Title.Trim(),
                ["description"] = a.Text is null ? null : await MentionsAsync(session.People, a.Text, ct),
                ["isDraft"] = a.Draft,
                ["workItemRefs"] = WorkQueries.ParseIds(a.WorkItems).Select(i => new { id = i.ToString(CultureInfo.InvariantCulture) }).ToArray(),
                ["reviewers"] = reviewers,
            };
            var pr = await client.PostAsync($"_apis/git/repositories/{repo.Id}/pullrequests", body, ct);
            if (!string.IsNullOrWhiteSpace(a.Tags))
                await SetTagsAsync(client, $"_apis/git/repositories/{repo.Id}/pullrequests/{pr.GetProperty("pullRequestId").GetInt32()}", a.Tags, ct);
            var words = Html.Words(a.Text);
            return $"created {Line(pr)}{(string.IsNullOrWhiteSpace(a.Tags) ? "" : $" [tags: {a.Tags}]")}" + (WorkQueries.ParseIds(a.WorkItems).Count == 0 ? "\nnote: no work item linked (branch policies often require one)" : "")
                   + (words > 150 ? $"\nnote: description has {words} words; usually ≤ 150 - what and why, changes, how to check" : "");
        }

        if (a.Id is not { } id) throw new ArgumentException($"{action} needs the PR id");
        var current = await GetAsync(session, a.Repo, id, ct);
        var repoId = Json.Str(Json.Obj(current, "repository"), "id")!;
        var baseUrl = $"_apis/git/repositories/{repoId}/pullrequests/{id}";
        switch (action)
        {
            case "update":
            {
                var changes = new Dictionary<string, object?>();
                if (!string.IsNullOrWhiteSpace(a.Title)) changes["title"] = a.Title.Trim();
                if (a.Text is not null) changes["description"] = await MentionsAsync(session.People, a.Text, ct);
                var link = WorkQueries.ParseIds(a.WorkItems);
                var people = await ReviewersAsync(session, a.Reviewers, a.RequiredReviewers, ct);
                if (changes.Count == 0 && link.Count == 0 && people.Count == 0)
                    throw new ArgumentException("update needs title, text, workItems, reviewers or requiredReviewers");
                if (changes.Count > 0) await client.SendAsync(HttpMethod.Patch, baseUrl, changes, "application/json", ct);
                // Adding a reviewer who is already there keeps their vote (only "required" changes).
                var votes = Json.Arr(current, "reviewers").ToDictionary(x => Json.Str(x, "id") ?? "", x => x.TryGetProperty("vote", out var v) ? v.GetInt32() : 0);
                foreach (var (who, required) in people)
                    await client.SendAsync(HttpMethod.Put, $"{baseUrl}/reviewers/{who.Id}", new { vote = votes.GetValueOrDefault(who.Id), isRequired = required }, "application/json", ct);
                // A work item is linked to a PR by an artifact link on the work item (what the web does).
                var projectId = Json.Str(Json.Obj(Json.Obj(current, "repository"), "project"), "id");
                var already = (await client.GetListAsync($"{baseUrl}/workitems", ct)).Select(w => Json.Str(w, "id")).ToHashSet();
                var linked = new List<int>();
                foreach (var wi in link.Where(w => !already.Contains(w.ToString(CultureInfo.InvariantCulture))))
                {
                    await session.Work.PatchAsync(wi, [new
                    {
                        op = "add", path = "/relations/-",
                        value = new { rel = "ArtifactLink", url = $"vstfs:///Git/PullRequestId/{projectId}%2F{repoId}%2F{id}", attributes = new { name = "Pull Request" } },
                    }], ct);
                    linked.Add(wi);
                }
                var parts = new List<string>();
                if (changes.ContainsKey("title")) parts.Add("title");
                if (changes.ContainsKey("description")) parts.Add("description");
                if (people.Count > 0) parts.Add("reviewers " + string.Join(", ", people.Select(p => p.Who.DisplayName + (p.Required ? " (required)" : ""))));
                if (linked.Count > 0) parts.Add("linked " + string.Join(", ", linked.Select(i => "#" + i)));
                if (link.Count > linked.Count) parts.Add("already linked " + string.Join(", ", link.Except(linked).Select(i => "#" + i)));
                var words = Html.Words(a.Text);
                return $"PR {id} updated: {string.Join("; ", parts)}" + (words > 150 ? $"\nnote: description has {words} words; usually ≤ 150 - what and why, changes, how to check" : "");
            }
            case "comment":
            {
                if (string.IsNullOrWhiteSpace(a.Text)) throw new ArgumentException("comment needs text");
                var thread = new Dictionary<string, object?>
                {
                    ["comments"] = new[] { new { parentCommentId = 0, content = await MentionsAsync(session.People, a.Text, ct), commentType = 1 } },
                    ["status"] = 1,
                };
                if (a.File is not null)
                {
                    var path = "/" + a.File.Trim().TrimStart('/');
                    thread["threadContext"] = a.Line is { } line
                        ? new { filePath = path, rightFileStart = new { line, offset = 1 }, rightFileEnd = new { line, offset = 1 } }
                        : new { filePath = path };
                }
                var t = await client.PostAsync(baseUrl + "/threads", thread, ct);
                return $"commented on PR {id} (thread {t.GetProperty("id").GetInt32()}{(a.File is null ? "" : $", {a.File}{(a.Line is { } l ? $":{l}" : "")}")})";
            }
            case "reply":
                if (a.Thread is not { } th || string.IsNullOrWhiteSpace(a.Text)) throw new ArgumentException("reply needs thread and text");
                await client.PostAsync($"{baseUrl}/threads/{th}/comments", new { parentCommentId = 1, content = await MentionsAsync(session.People, a.Text, ct), commentType = 1 }, ct);
                return $"replied in thread {th} of PR {id}";
            case "resolve":
            {
                if (a.Thread is not { } th2) throw new ArgumentException("resolve needs thread");
                var status = (a.Status ?? "fixed").Trim().ToLowerInvariant();
                if (status is not ("fixed" or "closed" or "wontfix" or "bydesign" or "active" or "pending"))
                    throw new ArgumentException("status is fixed, closed, wontFix, byDesign, active or pending");
                await client.SendAsync(HttpMethod.Patch, $"{baseUrl}/threads/{th2}", new { status = status switch { "wontfix" => "wontFix", "bydesign" => "byDesign", _ => status } }, "application/json", ct);
                return $"thread {th2} of PR {id} is now {status}";
            }
            case "vote":
            {
                if (a.Vote is null || !Votes.TryGetValue(a.Vote.Trim(), out var vote)) throw new ArgumentException($"vote is one of: {string.Join(", ", Votes.Keys)}");
                var (me, _) = await new Boards(session).MeAsync(ct);
                await client.SendAsync(HttpMethod.Put, $"{baseUrl}/reviewers/{me}", new { vote }, "application/json", ct);
                return $"voted on PR {id}: {VoteText(vote)}";
            }
            case "tag":
            {
                if (string.IsNullOrWhiteSpace(a.Tags)) throw new ArgumentException("tag needs tags: \"a; b\" adds, \"-c\" removes");
                var now = await SetTagsAsync(client, baseUrl, a.Tags, ct);
                return $"PR {id} tags: {(now.Count == 0 ? "none" : string.Join("; ", now))}";
            }
            case "autocomplete":
            {
                // Completes by itself once the policies pass, with these options; text is the merge commit message.
                var (me, _) = await new Boards(session).MeAsync(ct);
                var options = new Dictionary<string, object?>
                {
                    ["deleteSourceBranch"] = a.DeleteSourceBranch,
                    ["transitionWorkItems"] = false,
                };
                if (a.MergeStrategy is not null) options["mergeStrategy"] = a.MergeStrategy;
                if (!string.IsNullOrWhiteSpace(a.Text)) options["mergeCommitMessage"] = a.Text.Trim();
                await client.SendAsync(HttpMethod.Patch, baseUrl, new { autoCompleteSetBy = new { id = me }, completionOptions = options }, "application/json", ct);
                return $"PR {id} completes automatically when its policies pass" +
                       $"{(a.MergeStrategy is null ? "" : $", {a.MergeStrategy}")}{(a.DeleteSourceBranch ? ", source branch deleted" : "")}";
            }
            case "cancel_autocomplete":
                await client.SendAsync(HttpMethod.Patch, baseUrl, new { autoCompleteSetBy = new { id = "00000000-0000-0000-0000-000000000000" } }, "application/json", ct);
                return $"PR {id}: auto-complete cancelled";
            case "publish":
                await client.SendAsync(HttpMethod.Patch, baseUrl, new { isDraft = false }, "application/json", ct);
                return $"PR {id} is published (no longer a draft)";
            case "abandon":
                await client.SendAsync(HttpMethod.Patch, baseUrl, new { status = "abandoned" }, "application/json", ct);
                return $"PR {id} abandoned";
            default: // complete
            {
                var lastCommit = Json.Str(Json.Obj(current, "lastMergeSourceCommit"), "commitId");
                var body = new Dictionary<string, object?>
                {
                    ["status"] = "completed",
                    ["lastMergeSourceCommit"] = new { commitId = lastCommit },
                    ["completionOptions"] = new Dictionary<string, object?>
                    {
                        ["deleteSourceBranch"] = a.DeleteSourceBranch,
                        ["mergeStrategy"] = a.MergeStrategy,
                        ["transitionWorkItems"] = false,
                    },
                };
                var done = await client.SendAsync(HttpMethod.Patch, baseUrl, body, "application/json", ct);
                return $"PR {id}: {Json.Str(done, "status")}{(Json.Str(done, "mergeStatus") is { } ms ? $", merge {ms}" : "")}";
            }
        }
    }
}
