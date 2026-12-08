using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdoLens;

/// <summary>
/// Merge conflicts of a pull request: the list, one conflict as its conflicting hunks (base, source, target), and
/// resolving it - a whole side, hunk by hunk (the file is merged here, so Claude never sends it), or a merged text.
/// </summary>
public static partial class PrConflictQueries
{
    /// <summary>A text file's lines and the shape to write it back in (line ends, last line end, encoding).</summary>
    internal sealed record TextFile(List<string> Lines, string NewLine, bool FinalNewLine, Encoding Encoding, bool Binary)
    {
        public static readonly TextFile Empty = new([], "\r\n", true, new UTF8Encoding(false), false);

        public static TextFile Decode(byte[]? bytes)
        {
            if (bytes is null || bytes.Length == 0) return Empty;
            Encoding encoding;
            var skip = 0;
            if (bytes is [0xEF, 0xBB, 0xBF, ..]) { encoding = new UTF8Encoding(true); skip = 3; }
            else if (bytes is [0xFF, 0xFE, ..]) { encoding = new UnicodeEncoding(false, true); skip = 2; }
            else if (bytes is [0xFE, 0xFF, ..]) { encoding = new UnicodeEncoding(true, true); skip = 2; }
            else
            {
                // A NUL byte in a file without a UTF-16 mark: a binary (DLL, image, package).
                if (bytes.AsSpan(0, Math.Min(bytes.Length, 8000)).Contains((byte)0)) return Empty with { Binary = true };
                encoding = new UTF8Encoding(false);
            }
            var text = encoding.GetString(bytes, skip, bytes.Length - skip);
            var newLine = text.Contains("\r\n", StringComparison.Ordinal) || !text.Contains('\n') ? "\r\n" : "\n";
            var final = text.EndsWith('\n');
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (final) lines.RemoveAt(lines.Count - 1);
            return new TextFile(lines, newLine, final, encoding, false);
        }

        public byte[] Encode(IEnumerable<string> lines)
        {
            var text = string.Join(NewLine, lines) + (FinalNewLine ? NewLine : "");
            return [.. Encoding.GetPreamble(), .. Encoding.GetBytes(text)];
        }
    }

    static readonly string[] ContentTypes = ["editEdit", "addAdd"];

    static string Side(string? value) => value switch
    {
        "takeSourceContent" or "pickSourceAction" => "source",
        "takeTargetContent" or "pickTargetAction" => "target",
        "userMerged" => "merged",
        "autoMerged" => "merged automatically",
        _ => value ?? "",
    };

    static string Status(JsonElement c)
    {
        var status = Json.Str(c, "resolutionStatus") ?? "unresolved";
        var res = Json.Obj(c, "resolution");
        var how = Side(Json.Str(res, "mergeType") ?? Json.Str(res, "action"));
        return status == "unresolved" || how.Length == 0 ? status : $"{status} ({how})";
    }

    static string Place(string path) => AotDiff.IsAot(path) ? $"{AotDiff.ObjectName(path)} {path}" : path;

    static string Plural(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";

    sealed record Pr(Session Session, JsonElement Json, string BaseUrl, string Source, string Target);

    static async Task<Pr> PrAsync(Lens lens, string? connection, int id, string? repo, CancellationToken ct)
    {
        var session = lens.For(connection);
        var pr = await PullRequestQueries.GetAsync(session, repo, id, ct);
        var repoId = Json.Str(Json.Obj(pr, "repository"), "id")!;
        return new Pr(session, pr, $"_apis/git/repositories/{repoId}/pullRequests/{id}",
            Code.Short(Json.Str(pr, "sourceRefName")) ?? "source", Code.Short(Json.Str(pr, "targetRefName")) ?? "target");
    }

    /// <summary>The conflicts of a PR, one line each.</summary>
    public static async Task<string> ListAsync(Lens lens, string? connection, int id, string? repo, CancellationToken ct = default)
    {
        var pr = await PrAsync(lens, connection, id, repo, ct);
        var conflicts = await pr.Session.Client.GetListAsync(pr.BaseUrl + "/conflicts", ct);
        var mergeStatus = Json.Str(pr.Json, "mergeStatus") ?? "?";
        if (conflicts.Count == 0) return $"PR {id} ({pr.Target} <- {pr.Source}): no merge conflicts (merge {mergeStatus})";
        var open = conflicts.Count(c => (Json.Str(c, "resolutionStatus") ?? "unresolved") != "resolved");
        var sb = new StringBuilder($"PR {id} ({pr.Target} <- {pr.Source}), merge {mergeStatus}: {Plural(conflicts.Count, "conflict")}, {open} unresolved\n");
        foreach (var c in conflicts.OrderBy(c => c.GetProperty("conflictId").GetInt32()))
            sb.AppendLine($"{c.GetProperty("conflictId").GetInt32()}. [{Json.Str(c, "conflictType")}] {Place(Json.Str(c, "conflictPath") ?? "?")} - {Status(c)}");
        sb.Append($"ado_pr id={id} conflict=<n> shows a conflict's hunks; ado_pr_update action=conflict resolves it.");
        return sb.ToString();
    }

    sealed record Loaded(Pr Pr, JsonElement Conflict, string Type, string Path, TextFile Base, TextFile Source, TextFile Target);

    async static Task<Loaded> LoadAsync(Lens lens, string? connection, int id, string? repo, int conflictId, CancellationToken ct)
    {
        var pr = await PrAsync(lens, connection, id, repo, ct);
        var client = pr.Session.Client;
        JsonElement c;
        try { c = await client.GetAsync($"{pr.BaseUrl}/conflicts/{conflictId}", ct); }
        catch (AdoApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound)
        {
            throw new ArgumentException($"PR {id} has no conflict {conflictId}: ado_pr id={id} conflict=all lists them");
        }
        var repoId = Json.Str(Json.Obj(pr.Json, "repository"), "id")!;
        async Task<TextFile> Blob(string name) => Json.Str(Json.Obj(c, name), "objectId") is { Length: > 0 } sha
            ? TextFile.Decode(await client.GetBytesAsync($"_apis/git/repositories/{repoId}/blobs/{sha}?$format=octetstream", 20 * 1024 * 1024, ct))
            : TextFile.Empty;
        var type = Json.Str(c, "conflictType") ?? "";
        var (b, s, t) = ContentTypes.Contains(type)
            ? (await Blob("baseBlob"), await Blob("sourceBlob"), await Blob("targetBlob"))
            : (TextFile.Empty, TextFile.Empty, TextFile.Empty);
        return new Loaded(pr, c, type, Json.Str(c, "conflictPath") ?? "?", b, s, t);
    }

    [GeneratedRegex(@"^\s*<Name>(?<name>[^<]+)</Name>\s*$")]
    private static partial Regex NameLine();

    /// <summary>The X++ method of AOT XML that contains line <paramref name="at"/>, or null.</summary>
    internal static string? MethodAt(IReadOnlyList<string> lines, int at)
    {
        for (var i = Math.Min(at, lines.Count) - 1; i > 0; i--)
        {
            var trimmed = lines[i].Trim();
            if (trimmed == "</Method>") return null;
            if (NameLine().Match(lines[i]) is { Success: true } m && lines[i - 1].Trim() == "<Method>") return m.Groups["name"].Value;
        }
        return null;
    }

    static void Block(StringBuilder sb, string label, List<string> lines, int start, int max)
    {
        sb.AppendLine(lines.Count == 0 ? $"  {label}: (nothing)" : $"  {label} (line {start + 1}{(lines.Count > 1 ? $"-{start + lines.Count}" : "")}):");
        foreach (var (line, i) in lines.Take(max).Select((l, i) => (l, i))) sb.AppendLine($"    {start + i + 1,5}| {line}");
        if (lines.Count > max) sb.AppendLine($"    … {lines.Count - max} more line(s) (detail=full)");
    }

    /// <summary>One conflict: its conflicting hunks with a few lines around them, and what merged by itself.</summary>
    public static async Task<string> ShowAsync(Lens lens, string? connection, int id, string? repo, int conflictId, string? detail, CancellationToken ct = default)
    {
        var x = await LoadAsync(lens, connection, id, repo, conflictId, ct);
        var head = $"PR {id} conflict {conflictId} [{x.Type}] {Place(x.Path)} - {Status(x.Conflict)}";
        var resolve = $"ado_pr_update action=conflict id={id} conflict={conflictId}";
        if (!ContentTypes.Contains(x.Type))
            return $"{head}\n{TypeText(x.Type)}\nresolve: {resolve} take=source|target{(x.Type.StartsWith("rename", StringComparison.Ordinal) || x.Type.Contains("Rename") ? " (renames: resolve in the web or locally)" : "")}";
        if (x.Base.Binary || x.Source.Binary || x.Target.Binary)
            return $"{head}\nbinary file: no hunks to merge - keep one side.\nresolve: {resolve} take=source ({x.Pr.Source}) | take=target ({x.Pr.Target})";

        var regions = Merge3.Regions(x.Base.Lines, x.Source.Lines, x.Target.Lines);
        var hunks = regions.Where(r => r.Kind == Merge3.Kind.Conflict).ToList();
        var full = detail == "full";
        var max = full ? 2000 : 40;
        var sb = new StringBuilder(head).AppendLine();
        sb.AppendLine($"source = {x.Pr.Source} (the PR), target = {x.Pr.Target}; {Plural(hunks.Count, "conflicting hunk")}; merged by themselves: " +
                      $"{regions.Count(r => r.Kind == Merge3.Kind.Source)} change(s) of source, {regions.Count(r => r.Kind == Merge3.Kind.Target)} of target, " +
                      $"{regions.Count(r => r.Kind == Merge3.Kind.Both)} made the same on both");
        var aot = AotDiff.IsAot(x.Path);
        for (var n = 0; n < hunks.Count && (full || n < 15); n++)
        {
            var h = hunks[n];
            var method = aot ? MethodAt(x.Source.Lines, h.SourceStart + 1) ?? MethodAt(x.Target.Lines, h.TargetStart + 1) : null;
            sb.AppendLine($"hunk {n + 1}{(method is null ? "" : $" - method {method}")}:");
            var before = x.Source.Lines.Skip(Math.Max(0, h.SourceStart - 2)).Take(Math.Min(2, h.SourceStart)).ToList();
            if (before.Count > 0) sb.AppendLine("  before: " + string.Join(" / ", before.Select(l => Formatting.Collapse(l.Trim(), 80))));
            Block(sb, "base", h.Base, h.BaseStart, max);
            Block(sb, $"source", h.Source, h.SourceStart, max);
            Block(sb, $"target", h.Target, h.TargetStart, max);
        }
        if (!full && hunks.Count > 15) sb.AppendLine($"… {hunks.Count - 15} more hunk(s) (detail=full)");
        sb.Append($"resolve: {resolve} take=\"1:source;2:target\" (per hunk: source, target, base, source+target, target+source) | take=source | take=target | text=<the whole merged file>");
        return sb.ToString();
    }

    static string TypeText(string type) => type switch
    {
        "deleteEdit" => "deleted in source, changed in target",
        "editDelete" => "changed in source, deleted in target",
        "renameRename" => "renamed differently on both sides",
        "renameDelete" or "deleteRename" => "renamed on one side, deleted on the other",
        "renameAdd" or "addRename" => "renamed on one side to a path the other side added",
        "directoryFile" or "fileDirectory" => "a file on one side, a folder on the other",
        _ => type,
    };

    [GeneratedRegex(@"^\s*(?<n>\d+)\s*[:=]\s*(?<choice>[a-z+ ]+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex HunkChoice();

    /// <summary>"1:source; 2:target+source" as a choice per hunk number.</summary>
    internal static Dictionary<int, string> ParseHunks(string take)
    {
        var map = new Dictionary<int, string>();
        foreach (var part in take.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = HunkChoice().Match(part);
            if (!m.Success) throw new ArgumentException($"'{part}': per hunk write n:choice, e.g. take=\"1:source;2:target+source\"");
            map[int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture)] = m.Groups["choice"].Value.Replace(" ", "").ToLowerInvariant();
        }
        return map;
    }

    /// <summary>Resolves one conflict: take=source|target, take="1:source;2:target" (merged here) or text (the whole merged file).</summary>
    public static async Task<string> ResolveAsync(Lens lens, string? connection, int id, string? repo, int conflictId, string? take, string? text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(take) && text is null)
            throw new ArgumentException("conflict needs take (source | target | \"1:source;2:target\") or text (the whole merged file)");
        var x = await LoadAsync(lens, connection, id, repo, conflictId, ct);
        var side = take?.Trim().ToLowerInvariant();
        object resolution;
        string how;
        if (side is "source" or "target")
        {
            resolution = ContentTypes.Contains(x.Type)
                ? new { mergeType = side == "source" ? "takeSourceContent" : "takeTargetContent" }
                : x.Type is "deleteEdit" or "editDelete"
                    ? new { action = side == "source" ? "pickSourceAction" : "pickTargetAction" }
                    : throw new ArgumentException($"a {x.Type} conflict ({TypeText(x.Type)}) cannot be resolved here: resolve it in the web or locally");
            how = $"took {side} ({(side == "source" ? x.Pr.Source : x.Pr.Target)})";
        }
        else
        {
            if (!ContentTypes.Contains(x.Type)) throw new ArgumentException($"a {x.Type} conflict takes take=source or take=target");
            if (x.Source.Binary || x.Target.Binary) throw new ArgumentException("a binary file takes take=source or take=target");
            var shape = x.Source.Lines.Count > 0 ? x.Source : x.Target;
            List<string> merged;
            if (text is not null && string.IsNullOrWhiteSpace(take))
            {
                merged = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList();
                how = $"merged text ({Plural(merged.Count, "line")})";
            }
            else
            {
                var regions = Merge3.Regions(x.Base.Lines, x.Source.Lines, x.Target.Lines);
                var count = regions.Count(r => r.Kind == Merge3.Kind.Conflict);
                var choices = ParseHunks(take!);
                var missing = Enumerable.Range(1, count).Where(n => !choices.ContainsKey(n)).ToList();
                if (missing.Count > 0) throw new ArgumentException($"the file has {Plural(count, "conflicting hunk")}; no choice for {string.Join(", ", missing)}");
                if (choices.Keys.Where(n => n < 1 || n > count).Select(n => (int?)n).FirstOrDefault() is { } extra)
                    throw new ArgumentException($"hunk {extra} does not exist: the file has {Plural(count, "conflicting hunk")}");
                merged = Merge3.Resolve(regions, n => choices[n]);
                how = "merged hunk by hunk: " + string.Join(", ", choices.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}"));
            }
            resolution = new { mergeType = "userMerged", userMergedContent = shape.Encode(merged) };
        }

        var body = new Dictionary<string, object?>
        {
            ["conflictId"] = conflictId,
            ["conflictType"] = x.Type,
            ["resolution"] = resolution,
            ["resolutionStatus"] = "resolved",
        };
        var client = x.Pr.Session.Client;
        await client.SendAsync(HttpMethod.Patch, $"{x.Pr.BaseUrl}/conflicts/{conflictId}", body, "application/json", ct);
        var open = (await client.GetListAsync(x.Pr.BaseUrl + "/conflicts", ct)).Count(c => (Json.Str(c, "resolutionStatus") ?? "unresolved") != "resolved");
        return $"PR {id} conflict {conflictId} ({x.Path}) resolved: {how}. " +
               (open == 0 ? $"No conflicts left: Azure DevOps merges again with the resolutions - check the merge with ado_pr id={id}."
                          : $"{open} unresolved left: ado_pr id={id} conflict=all");
    }
}
