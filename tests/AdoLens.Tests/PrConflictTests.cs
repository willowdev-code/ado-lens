using System.Net;
using System.Text;
using System.Text.Json;

namespace AdoLens.Tests;

public class PrConflictTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), $"adolens-conflict-{Guid.NewGuid():N}");
    readonly List<(string Method, string Path, string Body)> writes = [];
    readonly Lens lens;
    bool firstResolved;

    static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    static HttpResponseMessage Bytes(byte[] body) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(body) { Headers = { ContentType = new("application/octet-stream") } },
    };

    // A class both branches changed: source changes the declaration and the limit, target adds a field and changes the
    // same limit line differently. CRLF and a BOM, as Visual Studio writes AOT XML.
    static string Xml(string declaration, string field, string limit) => string.Join("\r\n", (string[])[
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>",
        "<AxClass xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\">",
        "\t<Name>LoginService</Name>",
        "\t<SourceCode>",
        "\t\t<Declaration><![CDATA[",
        declaration,
        "{",
        .. (field.Length > 0 ? new[] { field } : []),
        "}",
        "]]></Declaration>",
        "\t\t<Methods>",
        "\t\t\t<Method>",
        "\t\t\t\t<Name>validate</Name>",
        "\t\t\t\t<Source><![CDATA[",
        "    public boolean validate()",
        "    {",
        limit,
        "    }",
        "",
        "]]></Source>",
        "\t\t\t</Method>",
        "\t\t</Methods>",
        "\t</SourceCode>",
        "</AxClass>"]) + "\r\n";

    static readonly string BaseXml = Xml("class LoginService", "", "        return limit > 3;");
    static readonly string SourceXml = Xml("public class LoginService", "", "        return limit > 5;");
    static readonly string TargetXml = Xml("class LoginService", "    int limit;", "        return limit >= 3;");

    static byte[] Bom(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)];

    const string Pr = """
        {"pullRequestId":482,"status":"active","title":"Login form","isDraft":false,"mergeStatus":"conflicts",
         "creationDate":"2026-10-14T08:00:00Z","createdBy":{"id":"ben","displayName":"Ben Kowalski"},
         "sourceRefName":"refs/heads/feature/1-login","targetRefName":"refs/heads/dev",
         "repository":{"id":"r1","name":"portal","project":{"id":"p1","name":"Demo"}},"reviewers":[]}
        """;

    string Conflict1 => $$"""
        {"conflictId":1,"conflictType":"editEdit","conflictPath":"/src/M/AxClass/LoginService.xml",
         "baseBlob":{"objectId":"b1"},"sourceBlob":{"objectId":"s1"},"targetBlob":{"objectId":"t1"},
         "resolution":{}{{(firstResolved ? ",\"resolutionStatus\":\"resolved\"" : "")}}}
        """;

    const string Conflict2 = """
        {"conflictId":2,"conflictType":"editEdit","conflictPath":"/bin/Service.dll",
         "baseBlob":{"objectId":"b2"},"sourceBlob":{"objectId":"s2"},"targetBlob":{"objectId":"t2"},"resolution":{}}
        """;

    const string Conflict3 = """
        {"conflictId":3,"conflictType":"deleteEdit","conflictPath":"/src/M/AxTable/OldTable.xml","targetBlob":{"objectId":"t3"},"resolution":{}}
        """;

    public PrConflictTests()
    {
        var conflicts = "/contoso/_apis/git/repositories/r1/pullRequests/482/conflicts";
        var ado = new DemoProject().Routes(new FakeAdo())
            .On("/contoso/_apis/git/pullrequests/482", Pr)
            .On("/contoso/_apis/git/repositories/r1/pullRequests/482/threads", """{"value":[]}""")
            .On("/contoso/_apis/git/repositories/r1/pullRequests/482/workitems", """{"value":[]}""")
            .On(conflicts, _ => Json($"{{\"value\":[{Conflict1},{Conflict2},{Conflict3}]}}"))
            .On(conflicts + "/1", r => Patch(r, Conflict1, 1))
            .On(conflicts + "/2", r => Patch(r, Conflict2, 2))
            .On(conflicts + "/3", r => Patch(r, Conflict3, 3))
            .On(conflicts + "/9", _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"not found"}""") })
            .On("/contoso/_apis/git/repositories/r1/blobs/b1", _ => Bytes(Bom(BaseXml)))
            .On("/contoso/_apis/git/repositories/r1/blobs/s1", _ => Bytes(Bom(SourceXml)))
            .On("/contoso/_apis/git/repositories/r1/blobs/t1", _ => Bytes(Bom(TargetXml)))
            .On("/contoso/_apis/git/repositories/r1/blobs/b2", _ => Bytes([0x4D, 0x5A, 0x00, 0x01]))
            .On("/contoso/_apis/git/repositories/r1/blobs/s2", _ => Bytes([0x4D, 0x5A, 0x00, 0x02]))
            .On("/contoso/_apis/git/repositories/r1/blobs/t2", _ => Bytes([0x4D, 0x5A, 0x00, 0x03]));
        var settings = new Settings { DefaultConnection = "contoso" };
        settings.Connections["contoso"] = new Connection { Organization = "contoso", Project = "Demo" };
        lens = new Lens(settings, "0.0.0", dir, _ => null, _ => "pat", _ => ado.Client());
    }

    HttpResponseMessage Patch(HttpRequestMessage r, string conflict, int id)
    {
        if (r.Method != HttpMethod.Patch) return Json(conflict);
        lock (writes) writes.Add((r.Method.Method, r.RequestUri!.AbsolutePath, r.Content!.ReadAsStringAsync().Result));
        if (id == 1) firstResolved = true;
        return Json(conflict);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void Changes_of_one_side_merge_by_themselves_and_overlapping_ones_conflict()
    {
        string[] b = ["a", "b", "c", "d", "e"];
        var clean = Merge3.Regions(b, ["a", "B", "c", "d", "e", "f"], ["a", "b", "c", "D", "e"]);
        Assert.DoesNotContain(clean, r => r.Kind == Merge3.Kind.Conflict);
        Assert.Equal(["a", "B", "c", "D", "e", "f"], Merge3.Resolve(clean, _ => throw new InvalidOperationException()));

        var both = Merge3.Regions(b, ["a", "b", "C1", "d", "e"], ["a", "b", "C2", "d", "e", "f"]);
        var hunk = Assert.Single(both, r => r.Kind == Merge3.Kind.Conflict);
        Assert.Equal(["c"], hunk.Base);
        Assert.Equal((2, 2, 2), (hunk.BaseStart, hunk.SourceStart, hunk.TargetStart));
        Assert.Equal(["a", "b", "C1", "C2", "d", "e", "f"], Merge3.Resolve(both, _ => "source+target"));
        Assert.Equal(["a", "b", "C2", "d", "e", "f"], Merge3.Resolve(both, _ => "target"));
        Assert.Equal(["a", "b", "c", "d", "e", "f"], Merge3.Resolve(both, _ => "base"));

        // The same change on both sides is no conflict; both adding different lines at the same place is.
        Assert.DoesNotContain(Merge3.Regions(b, ["a", "X", "c", "d", "e"], ["a", "X", "c", "d", "e"]), r => r.Kind == Merge3.Kind.Conflict);
        Assert.Single(Merge3.Regions([], ["x"], ["y"]), r => r.Kind == Merge3.Kind.Conflict);
        Assert.Throws<ArgumentException>(() => Merge3.Resolve(both, _ => "mine"));
    }

    [Fact]
    public void A_file_is_written_back_with_its_line_ends_and_encoding()
    {
        var file = PrConflictQueries.TextFile.Decode(Bom("one\r\ntwo\r\n"));
        Assert.Equal(["one", "two"], file.Lines);
        Assert.Equal(Bom("one\r\nthree\r\n"), file.Encode(["one", "three"]));

        var plain = PrConflictQueries.TextFile.Decode(Encoding.UTF8.GetBytes("a\nb"));
        Assert.Equal("a\nc", Encoding.UTF8.GetString(plain.Encode(["a", "c"])));
        Assert.True(PrConflictQueries.TextFile.Decode([0x4D, 0x5A, 0x00]).Binary);
    }

    [Fact]
    public async Task Conflicts_are_listed_with_their_object_and_state()
    {
        var text = (await PrConflictQueries.ListAsync(lens, null, 482, null)).Replace("\r", "");
        Assert.StartsWith("PR 482 (dev <- feature/1-login), merge conflicts: 3 conflicts, 3 unresolved\n", text);
        Assert.Contains("1. [editEdit] LoginService (class) /src/M/AxClass/LoginService.xml - unresolved", text);
        Assert.Contains("3. [deleteEdit] OldTable (table) /src/M/AxTable/OldTable.xml - unresolved", text);

        var pr = await PullRequestQueries.ShowAsync(lens, null, 482, null, null);
        Assert.Contains("merge conflicts: ado_pr id=482 conflict=all lists them", pr);
    }

    [Fact]
    public async Task A_conflict_shows_only_its_conflicting_hunks_with_the_method()
    {
        var text = (await PrConflictQueries.ShowAsync(lens, null, 482, null, 1, null)).Replace("\r", "");
        Assert.Contains("1 conflicting hunk; merged by themselves: 1 change(s) of source, 1 of target, 0 made the same on both", text);
        Assert.Contains("hunk 1 - method validate:", text);
        Assert.Contains("  base (line 16):\n       16|         return limit > 3;", text);
        Assert.Contains("  source (line 16):\n       16|         return limit > 5;", text);
        Assert.Contains("  target (line 17):\n       17|         return limit >= 3;", text);
        Assert.DoesNotContain("public class LoginService", text);
        Assert.Contains("take=\"1:source;2:target\"", text);

        Assert.Contains("binary file", await PrConflictQueries.ShowAsync(lens, null, 482, null, 2, null));
        Assert.Contains("deleted in source, changed in target", await PrConflictQueries.ShowAsync(lens, null, 482, null, 3, null));
        var missing = await Assert.ThrowsAsync<ArgumentException>(() => PrConflictQueries.ShowAsync(lens, null, 482, null, 9, null));
        Assert.Contains("conflict=all", missing.Message);
    }

    [Fact]
    public async Task Hunks_are_merged_here_and_sent_as_the_whole_file()
    {
        var missing = await Assert.ThrowsAsync<ArgumentException>(() => PrConflictQueries.ResolveAsync(lens, null, 482, null, 1, "2:source", null));
        Assert.Contains("no choice for 1", missing.Message);
        Assert.Empty(writes);

        var answer = await PrConflictQueries.ResolveAsync(lens, null, 482, null, 1, "1: source+target", null);
        Assert.StartsWith("PR 482 conflict 1 (/src/M/AxClass/LoginService.xml) resolved: merged hunk by hunk: 1 source+target. 2 unresolved left", answer);
        var (method, path, body) = Assert.Single(writes);
        Assert.Equal(("PATCH", "/contoso/_apis/git/repositories/r1/pullRequests/482/conflicts/1"), (method, path));
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal("editEdit", root.GetProperty("conflictType").GetString());
        Assert.Equal("resolved", root.GetProperty("resolutionStatus").GetString());
        Assert.Equal("userMerged", root.GetProperty("resolution").GetProperty("mergeType").GetString());

        // Both sides' changes are in, the conflict as asked; BOM and CRLF as in the branches.
        var merged = root.GetProperty("resolution").GetProperty("userMergedContent").GetBytesFromBase64();
        var expected = Xml("public class LoginService", "    int limit;", "        return limit > 5;\r\n        return limit >= 3;");
        Assert.Equal(Bom(expected), merged);
    }

    [Fact]
    public async Task A_whole_side_wins_for_binaries_and_deleted_files()
    {
        Assert.StartsWith("PR 482 conflict 2 (/bin/Service.dll) resolved: took target (dev)", await PrConflictQueries.ResolveAsync(lens, null, 482, null, 2, "target", null));
        Assert.Contains("\"mergeType\":\"takeTargetContent\"", writes[^1].Body);
        await PrConflictQueries.ResolveAsync(lens, null, 482, null, 3, "source", null);
        Assert.Contains("\"action\":\"pickSourceAction\"", writes[^1].Body);
        await Assert.ThrowsAsync<ArgumentException>(() => PrConflictQueries.ResolveAsync(lens, null, 482, null, 2, "1:source", null));
        await Assert.ThrowsAsync<ArgumentException>(() => PrConflictQueries.ResolveAsync(lens, null, 482, null, 1, null, null));
    }

    [Fact]
    public async Task A_merged_text_is_sent_in_the_file_shape()
    {
        await PrConflictQueries.ResolveAsync(lens, null, 482, null, 1, null, "line one\nline two\n");
        using var doc = JsonDocument.Parse(writes[^1].Body);
        Assert.Equal(Bom("line one\r\nline two\r\n"), doc.RootElement.GetProperty("resolution").GetProperty("userMergedContent").GetBytesFromBase64());
    }
}
