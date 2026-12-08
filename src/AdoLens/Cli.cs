using System.Text;

namespace AdoLens;

/// <summary>Setup and diagnostic commands; query commands print the same text as the MCP tools.</summary>
sealed class Cli(CommandLine cl, string version, bool showTokens = false)
{
    // Exit codes used by install.ps1.
    public const int RegistrationNeeded = 3;
    public const int NotConfigured = 4;
    public const int ConnectionFailed = 5;
    /// <summary>login without a project when the organization has several (unattended: the installer asks).</summary>
    public const int ProjectNeeded = 4;
    public const int ClaudeRunning = 7;

    public static void PrintUsage() => Console.WriteLine("""
        ADO Lens for Azure DevOps - work items, boards, wiki, Git and TFVC for AI assistants over MCP

        usage: adolens [command] [options]

          mcp (default)   run the MCP server over stdio (this is what Claude starts)
          login           add or update a connection: organization, default project and PAT
                            --org <name|url>  --project <name>  --team <name>  --connection <name>
                            --pat-stdin (read the PAT from standard input)  --default (make it the default connection)
          logout          remove the stored PAT of a connection        --connection <name> | --all
                            --remove: also the connection itself and its metadata cache
          connections     list the connections
          config          show or change settings
                            --connection <name> --project <name> --team <name>   (defaults of a connection)
                            --add-project <name> / --remove-project <name> (more projects of the organization; --project sets the default)
                            --code-project <name> (code, pull requests and pipelines in another project; "" clears)
                            --default-connection <name>  --mode po|dev|full  --usage-log true|false
                            --show-tokens true|false  --tool-loading auto|demand|all  --add-toolset <set>  --remove-toolset <set>  --confirm-above <n>
                            --language pl|en|auto (settings console and installer texts)
                            --download-dir <folder>|default (where save=true puts files; default Downloads\ADO Lens)
                            --connection <c> --label-languages "en-US, pl"|all  (languages review and label require)
          status          configuration, connection check, metadata and Claude registrations
                            --connection <name>  --offline  --quiet
          register        add / update the 'ado-lens' MCP server in Claude Desktop and Claude Code
                            --desktop | --code  --name <server>  --exe <path>  --check  --force
          unregister      remove it (only when it points to this exe, unless --any)
          refresh         fetch the work item structure of a project now     --connection  --project
          fields          same as the ado_fields tool: [--type <t>] [--field <f>] [--changes 30d] [--all] [--refresh]
          item <ids>      work items                     --include comments,history  --detail summary|normal|full
          query           --wiql "<WIQL>" | --query "<saved query path or id>"  [--top 50]
          create          --type <t> --title <t> [--description <md>] [--criteria <md>] [--assign <name>] [--parent <id>]
                            [--iteration <path|current>] [--area <path>] [--tags "a; b"] [--state <s>] [--field "Name=Value"]…
          update <ids>    or --wiql "<WIQL>"; same options as create, plus --reason, --comment <md>, --confirm <token>
          comment <id> <markdown with @[name] mentions>   --edit <comment id>|last (replace)  --delete <comment id> --confirm <token>
          link <id> <targets>  --type parent|child|related|predecessor|successor|duplicate|duplicate-of|tested-by|tests [--remove]
          sprint [current|next|previous|<name>]   --team <t> --detail summary|normal|full
          board [<board>]  --team <t>  --move <id> --column <name>  --detail summary|normal|full
          backlog          --level requirement|portfolio|task|<name>  --top 30  --move <id> --above <id> | --below <id>
          myday            --since 1d|3d|2w|yyyy-MM-dd (default: the previous working day)
          trace <id>       was it done as asked, and where is it (DEV / UAT / PROD)   --detail summary|full  --timing (how long each part took)
          changes <523 | C523 | "PR 482" | sha --repo <r>>   files, X++ methods; --file <name> for a diff
          pr [<id>]        PRs waiting for my review and mine (--list active: all); with id: reviewers, checks, threads
                            --merged <branch> [--since 7d] [--repo <r>] [--top 30]: completed into a branch, with work items
                            <id> --conflict all: merge conflicts; --conflict <n>: that conflict's hunks
          pipeline [<build id>]   recent builds (--definition <name> --branch <b> --top 10); with id: why it failed
                            --artifacts (list) | --artifact <name> [--part <file>] [--save [--to <folder>]]
                            --deployments [--definition <release>] [--stage <name>]: release deployments with dates
          wiki [<page path>]  --search <text>  --depth 2  --detail full  --wiki <name>
          wiki-write <page path>  --file <page.md> (or standard input)  --mode create|append|prepend|replace
                            --version <v> (for replace, from 'wiki <path>')  --comment <text>
          search <text>    work items, wiki and code in one search   --scope work;wiki;code  --top 10
          file <path>      a file ($/… TFVC, Git path with --repo, or a file name)  --version <v>  --part <X++ method>
                            --history (who changed it, when, for which work items)  --detail full
          skills           puts the skills of the mode into Claude Code (po-*, dev-*, all for full), removes the others
          review <change>  checks before testing: work item linked, labels in every language, X++ messages from labels,
                            no TODO;  --item <id>: every change of a work item and its tasks
          attachments <id> files of a work item; --file <name|number> reads one (PDF, Word, Excel, PowerPoint, e-mail,
                            ZIP, text; --pages 2-5, --part <file in a ZIP>); --save [--to <folder>] saves it; --add <path>
          label "<text>"   a D365 message as seen (values for %1 are fine) or @File:Id: label, languages, where used
          health           backlog hygiene of the team    --team <t>
          release-notes [current|previous|<sprint>]   or --since 14d [--until yyyy-MM-dd]   markdown for the wiki
          undo             revert a change made by ADO Lens (preview, then --confirm <token>)   --list  --item <n>  --id <work item>
          recipe           list | show <name> | save <name> --file <r.json> | delete <name>
                            run <name> [--param k=v]… [--confirm <token> | --yes (no preview: Task Scheduler)]
          api <path>      raw JSON of a GET request (development)
          stats           MCP calls of the last days: answer sizes, times, empty answers   --days 7 --top 10
                            --live: show every call as Claude makes it (tool, tokens, ms), until Ctrl+C
          setup           settings menu: mode, environments (change or add, for you or the team wiki), add or remove a
                            connection, status;  --wizard: the first-run questions in a row (used by the installer);
                            --window: the same in a window (Start menu "ADO Lens - settings")
          upgrade         is there a newer ADO Lens   --install (download, check SHA-256, run its installer)  --pre
          version         print the version

        --tokens after any command prints the estimated size of the answer ("[~230 tokens]");
        'config --show-tokens true' adds it to every answer, in the CLI and for Claude.

        PATs are kept in Windows Credential Manager ("ado-lens:<connection>"), never in files or in the Claude
        configuration. Without a stored PAT, ADOLENS_PAT_<CONNECTION> and then AZURE_DEVOPS_PAT are used.
        """);

    string SettingsPath => Settings.DefaultPath;
    string ServerName => cl.Opt("name") ?? ClaudeConfigs.DefaultServerName;
    string ExePath => cl.Opt("exe") ?? Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "adolens.exe");

    Lens NewLens() => Lens.Default(version);

    /// <summary>Prints an answer; with --tokens (or 'config --show-tokens true') followed by its estimated size.</summary>
    void Print(string answer)
    {
        Console.WriteLine(answer);
        if (showTokens || Settings.Load(SettingsPath).ShowTokens) Console.WriteLine(Usage.Footer(answer));
    }

    public async Task<int> LoginAsync()
    {
        var settings = Settings.Load(SettingsPath);
        string org;
        string? urlProject = null;
        try
        {
            var orgText = cl.Opt("org");
            var existing = cl.Peek("connection") is { } c0 && settings.Connections.TryGetValue(c0, out var e0) ? e0 : null;
            orgText ??= existing?.Organization
                ?? Prompt("Azure DevOps address (paste a link from the browser, e.g. https://dev.azure.com/contoso/Project): ");
            if (string.IsNullOrWhiteSpace(orgText)) { Console.Error.WriteLine("organization is required"); return 2; }
            org = Settings.NormalizeOrganization(orgText);
            urlProject = Settings.ProjectFromUrl(orgText);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        string name;
        try { name = Settings.NormalizeConnectionName(cl.Opt("connection") ?? org); }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 2; }
        var conn = settings.Connections.TryGetValue(name, out var stored) ? stored : new Connection();
        conn.Organization = org;

        // --pat-env NAME: the installer passes the PAT in an environment variable (never on a command line) and nobody
        // can answer questions, so nothing is asked.
        var patEnv = cl.Opt("pat-env");
        var unattended = patEnv is not null;
        var pat = patEnv is not null ? Environment.GetEnvironmentVariable(patEnv)
            : cl.Flag("pat-stdin") || Console.IsInputRedirected
            ? Console.In.ReadLine()
            : ReadSecret($"PAT for {org} (create it at https://dev.azure.com/{org}/_usersSettings/tokens; input hidden): ");
        pat = pat?.Trim();
        if (string.IsNullOrEmpty(pat)) { Console.Error.WriteLine("PAT is required"); return 2; }

        var client = new AdoClient(AdoClient.CreateHttpClient(org, pat, version), org);
        Console.Write($"checking access to https://dev.azure.com/{org} ... ");
        List<string> projects;
        try
        {
            var user = await client.WhoAmIAsync();
            projects = (await client.GetListAsync("_apis/projects?$top=500"))
                .Select(p => Json.Str(p, "name")).Where(p => p is not null).Select(p => p!).Order(StringComparer.OrdinalIgnoreCase).ToList();
            Console.WriteLine($"OK, signed in as {user}");
        }
        catch (Exception ex) when (ex is AdoApiException or HttpRequestException or TaskCanceledException)
        {
            Console.WriteLine("failed");
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("nothing was saved");
            return ConnectionFailed;
        }

        var project = NullIfEmpty(cl.Opt("project")) ?? urlProject ?? conn.Project;
        if (project is null && projects.Count == 1) project = projects[0];
        else if (project is null && projects.Count > 1 && unattended)
        {
            Console.Error.WriteLine($"which project? {string.Join(", ", projects.Take(30))}{(projects.Count > 30 ? ", …" : "")}");
            Console.Error.WriteLine("nothing was saved");
            return ProjectNeeded;
        }
        else if (project is null && projects.Count > 0 && !Console.IsInputRedirected)
            project = PickProject(projects);
        if (project is not null && projects.Count > 0 && !projects.Contains(project, StringComparer.OrdinalIgnoreCase))
            Console.WriteLine($"note: project '{project}' is not visible with this PAT");
        project = project is null ? null : projects.FirstOrDefault(p => p.Equals(project, StringComparison.OrdinalIgnoreCase)) ?? project;
        // Another project of the same organization is added to the connection, never put in place of its default.
        var added = project is not null && stored?.Project is { } before && !before.Equals(project, StringComparison.OrdinalIgnoreCase);
        if (project is not null) conn.AddProject(project);
        if (cl.Opt("team") is { } team) conn.Team = NullIfEmpty(team);

        CredentialStore.Write(name, org, pat);
        settings.Connections[name] = conn;
        if (cl.Flag("default") || settings.DefaultConnection is null || !settings.Connections.ContainsKey(settings.DefaultConnection))
            settings.DefaultConnection = name;
        settings.Save(SettingsPath);

        Console.WriteLine($"connection '{name}' saved{(settings.DefaultConnection == name ? " (default)" : "")}: {SettingsPath}");
        Console.WriteLine($"PAT saved in Windows Credential Manager: {CredentialStore.TargetFor(name)}");
        if (added)
            Console.WriteLine($"project {project} added to connection '{name}' (projects: {string.Join(", ", conn.AllProjects())}; default {conn.Project} - " +
                              $"change with 'adolens config --connection {name} --project {project}')");
        else if (conn.Project is { } p)
            Console.WriteLine($"default project: {p}");
        return 0;
    }

    static string? PickProject(List<string> projects)
    {
        Console.WriteLine("Projects:");
        for (var i = 0; i < projects.Count; i++) Console.WriteLine($"  [{i + 1}] {projects[i]}");
        var answer = Prompt("Default project (number or name, Enter to skip): ");
        if (string.IsNullOrWhiteSpace(answer)) return null;
        return int.TryParse(answer, out var n) && n >= 1 && n <= projects.Count ? projects[n - 1] : answer;
    }

    public int Logout()
    {
        var settings = Settings.Load(SettingsPath);
        if (cl.Flag("all"))
        {
            // Uninstall: every stored PAT of the connections in the settings.
            foreach (var conn in settings.Connections.Keys)
                Console.WriteLine(CredentialStore.Delete(conn) ? $"removed {CredentialStore.TargetFor(conn)}" : $"no stored PAT for '{conn}'");
            return 0;
        }
        var name = cl.Opt("connection") ?? settings.DefaultConnection;
        if (string.IsNullOrWhiteSpace(name)) { Console.WriteLine("no connection configured - nothing to remove"); return 0; }
        Console.WriteLine(CredentialStore.Delete(name)
            ? $"removed {CredentialStore.TargetFor(name)} from Windows Credential Manager"
            : $"no stored PAT for connection '{name}'");
        if (cl.Flag("remove")) RemoveConnection(name, patRemoved: true);
        return 0;
    }

    /// <summary>The whole connection: PAT, settings entry and its metadata cache.</summary>
    void RemoveConnection(string name, bool patRemoved = false)
    {
        if (!patRemoved && CredentialStore.Delete(name)) Console.WriteLine($"removed {CredentialStore.TargetFor(name)} from Windows Credential Manager");
        var settings = Settings.Load(SettingsPath);
        var key = settings.Connections.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (key is null) { Console.WriteLine($"no connection '{name}' in the settings"); return; }
        settings.Connections.Remove(key);
        if (string.Equals(settings.DefaultConnection, key, StringComparison.OrdinalIgnoreCase))
            settings.DefaultConnection = settings.Connections.Count == 1 ? settings.Connections.Keys.First() : null;
        settings.Save(SettingsPath);
        Console.WriteLine($"removed connection '{key}' from {SettingsPath}" +
                          (settings.DefaultConnection is { } d ? $"; default connection: {d}" : settings.Connections.Count > 1 ? "; set a default with 'adolens config --default-connection <name>'" : ""));
        var meta = Path.Combine(Settings.DataDir, "meta");
        foreach (var f in Directory.Exists(meta) ? Directory.GetFiles(meta, key + ".db*") : [])
        {
            try { File.Delete(f); }
            catch (IOException) { Console.WriteLine($"note: {f} is in use (an open Claude session) - delete it later"); }
        }
    }

    public int Connections()
    {
        var settings = Settings.Load(SettingsPath);
        if (settings.Connections.Count == 0) { Console.WriteLine("no connections - add one with 'adolens login'"); return 0; }
        foreach (var (name, c) in settings.Connections.OrderBy(kv => kv.Key))
        {
            var pat = CredentialStore.Read(name) is not null ? "PAT stored" : "no stored PAT";
            Console.WriteLine($"{(name.Equals(settings.DefaultConnection, StringComparison.OrdinalIgnoreCase) ? "*" : " ")} {name,-16} " +
                              $"https://dev.azure.com/{c.Organization}  project {c.Project ?? "-"}{(c.MoreProjects.Count > 0 ? $" (+ {string.Join(", ", c.MoreProjects)})" : "")}{(c.CodeProject is { } cp ? $"  code in {cp}" : "")}  team {c.Team ?? "-"}  ({pat})" +
                              (c.Environments.Count > 0 ? $"\n  {"",-16} environments: {string.Join(", ", c.Environments.Select(e => $"{e.Key} = {e.Value}"))}" : "") +
                (c.LabelLanguages.Count > 0 ? $"\n  {"",-16} label languages: {string.Join(", ", c.LabelLanguages)}" : ""));
        }
        return 0;
    }

    public int Config()
    {
        var settings = Settings.Load(SettingsPath);
        var changed = false;
        try
        {
            if (cl.Opt("connection") is { } name)
            {
                if (!settings.Connections.TryGetValue(name, out var conn))
                    throw new ArgumentException($"no connection named '{name}' - add it with 'adolens login --connection {name}'");
                if (cl.Opt("project") is { } p) { conn.SetDefaultProject(p); changed = true; }
                while (cl.Opt("add-project") is { } ap) { conn.AddProject(ap); changed = true; }
                while (cl.Opt("remove-project") is { } rp) { conn.MoreProjects.RemoveAll(x => x.Equals(rp.Trim(), StringComparison.OrdinalIgnoreCase)); changed = true; }
                if (cl.Opt("team") is { } t) { conn.Team = NullIfEmpty(t); changed = true; }
                if (cl.Opt("code-project") is { } cp) { conn.CodeProject = NullIfEmpty(cp); changed = true; }
                while (cl.Opt("env") is { } e)
                {
                    var eq = e.IndexOf('=');
                    if (eq <= 0 || eq == e.Length - 1) throw new ArgumentException($"--env takes branch=label, e.g. staging=UAT, not '{e}'");
                    conn.Environments[e[..eq].Trim()] = e[(eq + 1)..].Trim();
                    changed = true;
                }
                while (cl.Opt("remove-env") is { } r) { conn.Environments.Remove(r.Trim()); changed = true; }
                if (cl.Opt("label-languages") is { } ll)
                {
                    conn.LabelLanguages = SplitLanguages(ll);
                    changed = true;
                }
            }
            else if (cl.Peek("project") is not null || cl.Peek("team") is not null || cl.Peek("env") is not null || cl.Peek("remove-env") is not null
                     || cl.Peek("label-languages") is not null)
                throw new ArgumentException("--project / --team / --env / --label-languages need --connection <name>");
            if (cl.Opt("default-connection") is { } d)
            {
                if (!settings.Connections.ContainsKey(d)) throw new ArgumentException($"no connection named '{d}'");
                settings.DefaultConnection = settings.Connections.Keys.First(k => k.Equals(d, StringComparison.OrdinalIgnoreCase));
                changed = true;
            }
            if (cl.Opt("mode") is { } m) { settings.Mode = Settings.NormalizeMode(m); changed = true; Console.WriteLine(Skills.Sync(settings.Mode)); }
            if (cl.Opt("usage-log") is { } u)
            {
                settings.UsageLog = bool.TryParse(u, out var b) ? b : throw new ArgumentException("--usage-log takes true or false");
                changed = true;
            }
            while (cl.Opt("add-toolset") is { } add)
            {
                var toolset = Toolsets.Normalize(add);
                if (!settings.ExtraToolsets.Contains(toolset)) settings.ExtraToolsets.Add(toolset);
                changed = true;
            }
            while (cl.Opt("remove-toolset") is { } rem)
            {
                settings.ExtraToolsets.Remove(Toolsets.Normalize(rem));
                changed = true;
            }
            if (cl.Opt("download-dir") is { } dd)
            {
                settings.DownloadDir = string.IsNullOrWhiteSpace(dd) || dd.Trim().Equals("default", StringComparison.OrdinalIgnoreCase) ? null : dd.Trim();
                changed = true;
            }
            if (cl.Opt("language") is { } lang)
            {
                settings.Language = lang.Trim().ToLowerInvariant() switch
                {
                    "pl" or "polski" or "polish" => "pl",
                    "en" or "english" or "angielski" => "en",
                    "" or "auto" => null,
                    _ => throw new ArgumentException("--language takes pl, en or auto (the language of Windows)"),
                };
                changed = true;
            }
            if (cl.Opt("show-tokens") is { } st)
            {
                settings.ShowTokens = bool.TryParse(st, out var b) ? b : throw new ArgumentException("--show-tokens takes true or false");
                changed = true;
            }
            if (cl.Opt("tool-loading") is { } tl)
            {
                settings.ToolLoading = Settings.NormalizeToolLoading(tl);
                changed = true;
            }
            if (cl.Opt("confirm-above") is { } ca)
            {
                settings.ConfirmBulkAbove = int.TryParse(ca, out var n) && n >= 0 ? n : throw new ArgumentException("--confirm-above takes a number (0 previews every update)");
                changed = true;
            }
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        if (changed) settings.Save(SettingsPath);
        Console.WriteLine($"settings: {SettingsPath}{(changed ? " (saved)" : "")}");
        Console.WriteLine($"mode: {settings.Mode} (tool groups: {string.Join(", ", Toolsets.Active(settings).OrderBy(t => Array.IndexOf(Toolsets.All, t)))}; "
                          + settings.ToolLoading switch
                          {
                              "all" => "all loaded at start)",
                              "demand" => "core at start, the rest when Claude needs them)",
                              _ => "auto: on demand in Claude Code, all at start in other clients)",
                          });
        Console.WriteLine($"usage log: {(settings.UsageLog ? "on" : "off")}   token footer: {(settings.ShowTokens ? "on" : "off")}   preview updates of more than {settings.ConfirmBulkAbove} items   default connection: {settings.DefaultConnection ?? "-"}");
        return Connections();
    }

    public async Task<int> StatusAsync()
    {
        var quiet = cl.Flag("quiet");
        var connection = cl.Opt("connection");
        var offline = cl.Flag("offline");
        int result = 0;
        try { AdoLens.Config.Resolve(Settings.Load(SettingsPath), connection, Environment.GetEnvironmentVariable, CredentialStore.Read); }
        catch (InvalidOperationException) { result = NotConfigured; }

        var text = await Queries.StatusAsync(NewLens(), connection, offline);
        if (text.Contains("connection FAILED", StringComparison.Ordinal)) result = ConnectionFailed;
        if (quiet) return result;

        Console.WriteLine(text);
        Console.WriteLine($"exe: {ExePath}");
        Console.WriteLine($"settings: {SettingsPath}{(File.Exists(SettingsPath) ? "" : " (not created yet)")}");
        Console.WriteLine("Claude:");
        foreach (var (path, _) in ClaudeConfigs.Targets(false, false))
        {
            var command = ClaudeConfigs.RegisteredCommand(path, ServerName);
            var state = command is null ? "not registered"
                : ClaudeConfigs.IsUpToDate(path, ServerName, ExePath) ? "OK" : $"points to {command} - run 'adolens register'";
            Console.WriteLine($"  '{ServerName}' in {path}: {state}");
            var plain = ClaudeConfigs.EntriesWithPlainTextPat(path);
            if (plain.Count > 0)
                Console.WriteLine($"  warning: {string.Join(", ", plain.Select(n => $"'{n}'"))} keep(s) a PAT in plain text in this file");
        }
        return result;
    }

    public int Register()
    {
        var exe = Path.GetFullPath(ExePath);
        var targets = ClaudeConfigs.Targets(cl.Flag("desktop"), cl.Flag("code"));
        if (targets.Count == 0) { Console.WriteLine("no Claude Desktop / Claude Code configuration found"); return 0; }

        var pending = targets.Where(t => !ClaudeConfigs.IsUpToDate(t.Path, ServerName, exe)).ToList();
        if (cl.Flag("check"))
        {
            foreach (var (path, _) in targets)
                Console.WriteLine($"  '{ServerName}' in {path}: {(pending.Any(p => p.Path == path) ? "needs update" : "up to date")}");
            return pending.Count > 0 ? RegistrationNeeded : 0;
        }

        if (pending.Any(t => t.IsDesktop) && !cl.Flag("force") && ClaudeConfigs.IsClaudeDesktopRunning())
        {
            Console.Error.WriteLine("Claude Desktop is running and would overwrite the change. Quit it (tray icon -> Quit) and run this again,");
            Console.Error.WriteLine("or use install.ps1, which waits for Claude to close and starts it again. Still running in this session:");
            foreach (var (pid, file) in ClaudeConfigs.ClaudeDesktopProcesses()) Console.Error.WriteLine($"  PID {pid}  {file}");
            return ClaudeRunning;
        }

        foreach (var (path, _) in targets)
        {
            try
            {
                Console.WriteLine(ClaudeConfigs.Register(path, ServerName, exe)
                    ? $"registered '{ServerName}' in {path}"
                    : $"'{ServerName}' already up to date in {path}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                Console.Error.WriteLine($"{path}: {ex.Message}");
                return 1;
            }
        }
        if (pending.Count > 0)
            Console.WriteLine("start Claude Desktop again / start a new Claude Code session to pick this up");
        return 0;
    }

    public int Unregister()
    {
        var exe = Path.GetFullPath(ExePath);
        var any = cl.Flag("any");
        var targets = ClaudeConfigs.Targets(cl.Flag("desktop"), cl.Flag("code"));
        var owned = targets.Where(t => ClaudeConfigs.RegisteredCommand(t.Path, ServerName) is { } cmd
            && (any || string.Equals(Path.GetFullPath(cmd), exe, StringComparison.OrdinalIgnoreCase))).ToList();
        if (cl.Flag("check"))
            return owned.Count > 0 ? RegistrationNeeded : 0;
        if (owned.Any(t => t.IsDesktop) && !cl.Flag("force") && ClaudeConfigs.IsClaudeDesktopRunning())
        {
            Console.Error.WriteLine("Claude Desktop is running and would overwrite the change. Quit it (tray icon -> Quit) and run this again.");
            return ClaudeRunning;
        }
        foreach (var (path, _) in targets)
            Console.WriteLine(ClaudeConfigs.Unregister(path, ServerName, exe, any) switch
            {
                ClaudeConfigs.UnregisterResult.Removed => $"removed '{ServerName}' from {path}",
                ClaudeConfigs.UnregisterResult.OtherInstallation => $"left alone in {path}: '{ServerName}' points to another installation; use --any to remove it anyway",
                _ => $"not registered in {path}",
            });
        return 0;
    }

    public async Task<int> RefreshAsync()
    {
        var session = NewLens().For(cl.Opt("connection"));
        var project = session.Project(cl.Opt("project"));
        Console.Write($"fetching the work item structure of {project} ... ");
        var (snap, changes) = await session.Meta.RefreshAsync(project);
        Console.WriteLine($"{snap.Types.Count} types, {snap.FieldsByType.Values.Sum(f => f.Count)} type fields, {changes.Count} change(s) since the last refresh");
        Console.WriteLine($"stored in {session.Meta.Store.Path}");
        return 0;
    }

    public async Task<int> FieldsAsync()
    {
        Print(await Queries.FieldsAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("type") ?? cl.Positional.FirstOrDefault(),
            cl.Opt("field"), cl.Opt("changes"), cl.Flag("all"), cl.Flag("refresh")));
        return 0;
    }

    public async Task<int> ItemAsync()
    {
        Print(await WorkQueries.ItemAsync(NewLens(), cl.Opt("connection"), string.Join(';', cl.Positional), cl.Opt("include"), cl.Opt("detail")));
        return 0;
    }

    public async Task<int> QueryAsync()
    {
        var top = int.TryParse(cl.Opt("top"), out var t) ? t : 50;
        Print(await WorkQueries.QueryAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("wiql"), cl.Opt("query"), top));
        return 0;
    }

    /// <summary>--field "Name=Value", repeatable.</summary>
    Dictionary<string, string>? FieldOptions()
    {
        Dictionary<string, string>? fields = null;
        while (cl.Opt("field") is { } f)
        {
            var eq = f.IndexOf('=');
            if (eq <= 0) throw new ArgumentException($"--field takes Name=Value, not '{f}'");
            (fields ??= new(StringComparer.OrdinalIgnoreCase))[f[..eq].Trim()] = f[(eq + 1)..];
        }
        return fields;
    }

    public async Task<int> CreateAsync()
    {
        var type = cl.Opt("type") ?? throw new ArgumentException("--type is required");
        var r = new WriteRequest
        {
            Title = cl.Opt("title"), Description = cl.Opt("description"), AcceptanceCriteria = cl.Opt("criteria"), AssignedTo = cl.Opt("assign"),
            Parent = int.TryParse(cl.Opt("parent"), out var p) ? p : null, Iteration = cl.Opt("iteration"), Area = cl.Opt("area"),
            Tags = cl.Opt("tags"), State = cl.Opt("state"), Fields = FieldOptions(), Template = cl.Opt("template"),
        };
        Print(await WorkQueries.CreateAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), type, r));
        return 0;
    }

    public async Task<int> UpdateAsync()
    {
        var lens = NewLens();
        var r = new WriteRequest
        {
            Title = cl.Opt("title"), Description = cl.Opt("description"), AcceptanceCriteria = cl.Opt("criteria"), State = cl.Opt("state"),
            Reason = cl.Opt("reason"), AssignedTo = cl.Opt("assign"), Iteration = cl.Opt("iteration"), Area = cl.Opt("area"),
            Tags = cl.Opt("tags"), Fields = FieldOptions(),
        };
        var ids = cl.Opt("ids") ?? (cl.Positional.Count > 0 ? string.Join(';', cl.Positional) : null);
        var wiql = cl.Peek("wiql");
        if (ids is null && wiql is null && r.IsEmpty && cl.Peek("comment") is null)
        {
            // "update" alone is easily taken for updating the program.
            Console.Error.WriteLine("update changes work items: adolens update <ids> --state <s> | --field \"Name=Value\" | --comment <text>…");
            Console.Error.WriteLine("to update ADO Lens itself: adolens upgrade --install");
            return 2;
        }
        Print(await WorkQueries.UpdateAsync(lens, cl.Opt("connection"), ids, cl.Opt("wiql"), r, cl.Opt("comment"), cl.Opt("confirm"), lens.Settings.ConfirmBulkAbove));
        return 0;
    }

    public async Task<int> CommentAsync()
    {
        var delete = cl.Opt("delete") is { } d && int.TryParse(d, out var dn) ? dn : (int?)null;
        if (cl.Positional.Count < 1 || !int.TryParse(cl.Positional[0], out var id) || (cl.Positional.Count < 2 && delete is null))
        {
            Console.Error.WriteLine("usage: adolens comment <id> <text> [--edit <comment id>|last]  |  adolens comment <id> --delete <comment id> [--confirm <token>]");
            return 2;
        }
        Print(await WorkQueries.CommentAsync(NewLens(), cl.Opt("connection"), id, string.Join(' ', cl.Positional.Skip(1)), cl.Opt("edit"), delete, cl.Opt("confirm")));
        return 0;
    }

    public async Task<int> LinkAsync()
    {
        if (cl.Positional.Count < 2 || !int.TryParse(cl.Positional[0], out var id)) { Console.Error.WriteLine("usage: adolens link <id> <targets> --type parent|child|related|…"); return 2; }
        Print(await WorkQueries.LinkAsync(NewLens(), cl.Opt("connection"), id, string.Join(';', cl.Positional.Skip(1)),
            cl.Opt("type") ?? "related", cl.Flag("remove")));
        return 0;
    }

    static int? Int(string? s) => int.TryParse(s, out var v) ? v : null;

    public async Task<int> SprintAsync()
    {
        Print(await BoardQueries.SprintAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team"),
            cl.Positional.Count > 0 ? string.Join(' ', cl.Positional) : null, cl.Opt("detail")));
        return 0;
    }

    public async Task<int> BoardAsync()
    {
        Print(await BoardQueries.BoardAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team"),
            cl.Positional.Count > 0 ? string.Join(' ', cl.Positional) : null, Int(cl.Opt("move")), cl.Opt("column"), cl.Opt("detail")));
        return 0;
    }

    public async Task<int> BacklogAsync()
    {
        Print(await BoardQueries.BacklogAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team"), cl.Opt("level"),
            Int(cl.Opt("top")) ?? 30, Int(cl.Opt("move")), Int(cl.Opt("above")), Int(cl.Opt("below"))));
        return 0;
    }

    public async Task<int> MyDayAsync()
    {
        Print(await BoardQueries.MyDayAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("since")));
        return 0;
    }

    public async Task<int> UpdateCommandAsync()
    {
        var (text, failed) = await Updater.RunAsync(cl.Flag("install"), cl.Flag("pre"));
        (failed ? Console.Error : Console.Out).WriteLine(text);
        return failed ? 1 : 0;
    }

    /// <summary>
    /// The interactive setup after the connection: who uses it (mode) and where code goes (environments), saved for this
    /// user or for the whole team on the wiki. Every question has a default, Enter accepts it.
    /// </summary>
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetACP();

    /// <summary>
    /// For the installer wizard, on the default (or given) connection and its project:
    /// --detect [--out file]: "existing&lt;TAB&gt;&lt;flow&gt;&lt;TAB&gt;&lt;source&gt;" when a map is in use, else "row&lt;TAB&gt;key&lt;TAB&gt;guess" per
    /// stage or branch found (written in the system ANSI code page, which the wizard reads);
    /// --env "key=name; …" [--scope local|team]: saves the map without questions.
    /// </summary>
    async Task<int> SetupUnattendedAsync()
    {
        var lens = NewLens();
        var session = lens.For(cl.Opt("connection"));
        var project = session.Project(null);
        if (cl.Flag("detect"))
        {
            var lines = new List<string>();
            var (effective, source) = await EnvironmentFlow.EffectiveAsync(session, project, default);
            if (effective.Count > 0) lines.Add($"existing\t{string.Join(" -> ", effective.Values)}\t{source}");
            // --sources adds where each comes from (the installer reads three columns only).
            else if (cl.Flag("sources")) lines.AddRange((await EnvironmentFlow.DetectWithSourcesAsync(session, project, default)).Select(d => $"row\t{d.Key}\t{d.Guess}\t{d.Source}"));
            else lines.AddRange((await EnvironmentFlow.DetectAsync(session, project, default)).Select(d => $"row\t{d.Key}\t{d.Guess}"));
            if (cl.Opt("out") is { } file)
            {
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                File.WriteAllLines(file, lines, System.Text.Encoding.GetEncoding((int)GetACP()));
            }
            else lines.ForEach(Console.WriteLine);
            return 0;
        }
        var env = cl.Opt("env")!;
        var scope = cl.Opt("scope") ?? "local";
        Print(await Queries.SettingsAsync(lens, session.Config.Connection, project, env, scope));
        return 0;
    }

    public async Task<int> SetupAsync()
    {
        if (cl.Flag("detect") || cl.Peek("env") is not null) return await SetupUnattendedAsync();
        var path = SettingsPath;
        var settings = Settings.Load(path);
        if (settings.Connections.Count == 0)
        {
            Console.WriteLine(Ui.T("No Azure DevOps connection yet - let's add one.", "Nie ma jeszcze połączenia z Azure DevOps - dodajmy je."));
            var login = await LoginAsync();
            if (login != 0) return login;
            settings = Settings.Load(path);
        }
        var interactive = !Console.IsInputRedirected;
        // Run again later (Start menu "ADO Lens - settings"): a menu to change one thing at a time.
        if (interactive && !cl.Flag("wizard") && cl.Peek("mode") is null) return await SetupMenuAsync();

        // 1. Who uses it.
        if (cl.Opt("mode") is { } m) settings.Mode = Settings.NormalizeMode(m);
        else if (interactive)
        {
            Console.WriteLine();
            Console.WriteLine(Ui.T("Who will use ADO Lens here?", "Kto będzie tu używał ADO Lens?"));
            Console.WriteLine(Ui.T("  1. Product Owner - work items, sprints, board, wiki, checking delivered work",
                                   "  1. Product Owner - work itemy, sprinty, tablica, wiki, sprawdzanie wykonanej pracy"));
            Console.WriteLine(Ui.T("  2. Developer - work items, wiki, code, pull requests, pipelines",
                                   "  2. Programista - work itemy, wiki, kod, pull requesty, pipeline'y"));
            Console.WriteLine(Ui.T("  3. Everything", "  3. Wszystko"));
            var current = settings.Mode switch { "dev" => "2", "full" => "3", _ => "1" };
            var answer = Prompt(Ui.T($"Choice [{current}]: ", $"Wybór [{current}]: "));
            settings.Mode = (string.IsNullOrWhiteSpace(answer) ? current : answer.Trim()) switch { "2" => "dev", "3" => "full", _ => "po" };
        }
        settings.Save(path);
        Console.WriteLine(Skills.Sync(settings.Mode));

        // 2. Where code goes, per connection.
        var lens = NewLens();
        foreach (var name in settings.Connections.Keys.ToList())
        {
            Session session;
            try { session = lens.For(name); }
            catch (InvalidOperationException ex) { Console.WriteLine($"{name}: {ex.Message}"); continue; }
            if (session.Config.Project is not { } project) continue;
            Console.WriteLine();
            await EnvironmentsAsync(name, session, project, interactive, change: false);
        }
        return 0;
    }

    static bool Yes(string? answer) => (answer ?? "").Trim().ToLowerInvariant() is "y" or "yes" or "t" or "tak";

    /// <summary>
    /// Asks for the environment names of a connection's project. With <paramref name="change"/> an existing map is
    /// edited (its names offered, new stages and branches added at the end); otherwise an existing map is only shown.
    /// </summary>
    async Task EnvironmentsAsync(string name, Session session, string project, bool interactive, bool change)
    {
        var (effective, source) = await EnvironmentFlow.EffectiveAsync(session, project, default);
        if (effective.Count > 0)
            Console.WriteLine(Ui.T($"{name} / {project}: code goes {string.Join(" -> ", effective.Values)} ({source}).",
                                   $"{name} / {project}: kod trafia kolejno na {string.Join(" -> ", effective.Values)} ({source})."));
        if (effective.Count > 0 && !change) return;
        var found = (await EnvironmentFlow.DetectWithSourcesAsync(session, project, default)).Where(d => !effective.ContainsKey(d.Key)).ToList();
        if ((effective.Count == 0 && found.Count == 0) || !interactive)
        {
            Console.WriteLine(Ui.T($"{name} / {project}: no release stages or long-lived branches found - Claude will ask when needed.",
                                   $"{name} / {project}: nie znaleziono etapów release'ów ani gałęzi - Claude zapyta, gdy będzie trzeba."));
            return;
        }
        Console.WriteLine(Ui.T($"{name} / {project}: where does code go before it reaches production?",
                               $"{name} / {project}: przez jakie środowiska przechodzi kod, zanim trafi na produkcję?"));
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // 1. The map in use: Enter keeps a name, '-' removes it.
        if (effective.Count > 0)
            Console.WriteLine(Ui.T("In use - Enter keeps [the name], '-' removes it:", "W użyciu - Enter zostawia [nazwę], '-' usuwa:"));
        foreach (var (key, current) in effective)
        {
            var label = Prompt($"  {key} [{current}]: ");
            if (label == "-") continue;
            map[key] = string.IsNullOrWhiteSpace(label) ? current : label.Trim();
        }
        // 2. What was found, as in the settings window: no name until given, so a project with many repositories does
        // not save every branch. Many rows: narrow them down first.
        if (found.Count > 8)
        {
            var repos = found.Select(f => EnvMap.RepoOf(f.Key)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            Console.WriteLine(Ui.T($"Found {found.Count}: {found.Count(f => EnvMap.RepoOf(f.Key) is null)} TFVC branches or release stages, the rest in {repos.Count} repositories ({string.Join(", ", repos.Take(12))}{(repos.Count > 12 ? ", …" : "")}).",
                                   $"Znaleziono {found.Count}: gałęzie TFVC lub etapy release'ów: {found.Count(f => EnvMap.RepoOf(f.Key) is null)}, reszta w {repos.Count} repozytoriach ({string.Join(", ", repos.Take(12))}{(repos.Count > 12 ? ", …" : "")})."));
            var only = Prompt(Ui.T("  go through: Enter = all, '-' = only TFVC branches and release stages, or repositories / text (e.g. D365FO): ",
                                   "  które przejrzeć: Enter = wszystkie, '-' = tylko gałęzie TFVC i etapy, albo repozytoria / tekst (np. D365FO): "))?.Trim();
            if (only == "-") found = found.Where(f => EnvMap.RepoOf(f.Key) is null).ToList();
            else if (!string.IsNullOrEmpty(only))
            {
                var words = only.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
                found = found.Where(f => words.Any(w => f.Key.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
            }
        }
        if (found.Count > 0)
            Console.WriteLine(Ui.T("Found - type the name as people say it (e.g. UAT (sbx03)), '+' takes the hint, Enter skips:",
                                   "Znalezione - wpisz nazwę, jakiej używacie (np. UAT (sbx03)), '+' przyjmuje podpowiedź, Enter pomija:"));
        foreach (var (key, hint, from) in found)
        {
            // Where it comes from: two "Main" or "Release" are told apart by their path or release.
            if (from.Length > 0) Console.WriteLine($"    ({from})");
            var label = Prompt($"  {key}{(hint is null ? "" : Ui.T($" (looks like {hint})", $" (wygląda na {hint})"))}: ")?.Trim();
            if (label == "+" && hint is not null) map[key] = hint;
            else if (!string.IsNullOrEmpty(label) && label != "+" && label != "-") map[key] = label;
        }
        // Something the search did not find (a release stage that has not run yet, a branch in another project).
        while (Prompt(Ui.T("  another one (branch or Release/Stage=name, Enter = done): ", "  kolejne (gałąź albo Release/Etap=nazwa, Enter = koniec): ")) is { Length: > 0 } extra)
        {
            var eq = extra.IndexOf('=');
            if (eq > 0) map[extra[..eq].Trim()] = extra[(eq + 1)..].Trim();
            else Console.WriteLine(Ui.T("    write it as key=name, e.g. release=PROD", "    zapisz jako klucz=nazwa, np. release=PROD"));
        }
        if (map.Count == 0) return;
        var teamNow = source.StartsWith("team", StringComparison.Ordinal);
        var forTeam = Yes(Prompt(Ui.T($"Save for the whole team on the project's wiki page \"ADO Lens\"? [{(teamNow ? "Y/n" : "y/N")}]: ",
                                      $"Zapisać dla całego zespołu na stronie wiki projektu \"ADO Lens\"? [{(teamNow ? "T/n" : "t/N")}]: ")) is { Length: > 0 } a ? a : teamNow ? "y" : "n");
        if (forTeam)
        {
            try
            {
                var url = await session.Team.SaveAsync(project, map, default);
                Console.WriteLine(Ui.T($"saved on the wiki: {url}", $"zapisane na wiki: {url}"));
                // A local map would hide the team's one: drop it.
                if (session.Config.Environments.Count > 0)
                {
                    var s = Settings.Load(SettingsPath);
                    s.Connections[name].Environments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    s.Save(SettingsPath);
                    Console.WriteLine(Ui.T("your own map was removed, the team's is used now", "twoja własna mapa została usunięta, teraz obowiązuje zespołowa"));
                }
                return;
            }
            catch (AdoApiException ex)
            {
                Console.WriteLine(Ui.T($"could not write the wiki page ({ex.Message}) - saving for you only",
                                       $"nie udało się zapisać strony wiki ({ex.Message}) - zapisuję tylko dla ciebie"));
            }
        }
        var settings = Settings.Load(SettingsPath);
        settings.Connections[name].Environments = map;
        settings.Save(SettingsPath);
        Console.WriteLine(Ui.T("saved in your settings", "zapisane w twoich ustawieniach"));
    }

    /// <summary>The settings menu: one thing at a time, until Enter.</summary>
    async Task<int> SetupMenuAsync()
    {
        while (true)
        {
            var settings = Settings.Load(SettingsPath);
            Console.WriteLine();
            Console.WriteLine(Ui.T($"ADO Lens {version} - settings", $"ADO Lens {version} - ustawienia"));
            Console.WriteLine(Ui.T($"  mode: {settings.Mode}; connections: {string.Join(", ", settings.Connections.Keys.Select(k => k == settings.DefaultConnection ? k + " (default)" : k))}",
                                   $"  tryb: {settings.Mode}; połączenia: {string.Join(", ", settings.Connections.Keys.Select(k => k == settings.DefaultConnection ? k + " (domyślne)" : k))}"));
            Console.WriteLine(Ui.T("  1. Who uses it (mode)", "  1. Kto używa (tryb)"));
            Console.WriteLine(Ui.T("  2. Environments (where code goes) - change or add", "  2. Środowiska (gdzie trafia kod) - zmiana lub dodanie"));
            Console.WriteLine(Ui.T("  3. Add a connection (another organization or company)", "  3. Dodaj połączenie (inna organizacja lub firma)"));
            Console.WriteLine(Ui.T("  4. Remove a connection", "  4. Usuń połączenie"));
            Console.WriteLine(Ui.T("  5. Status (is everything working)", "  5. Status (czy wszystko działa)"));
            Console.WriteLine(Ui.T("  6. Language: Polish / English", "  6. Język: polski / angielski"));
            Console.WriteLine(Ui.T("  7. Required label languages (checks of D365 changes)", "  7. Wymagane języki etykiet (kontrola zmian D365)"));
            Console.WriteLine(Ui.T($"  8. Download folder: {Downloads.BaseDir(settings)}", $"  8. Folder pobierania: {Downloads.BaseDir(settings)}"));
            Console.WriteLine(Ui.T($"  9. Tools at start: {settings.ToolLoading}", $"  9. Narzędzia na start: {settings.ToolLoading}"));
            var choice = Prompt(Ui.T("Choice (Enter = done): ", "Wybór (Enter = koniec): "));
            switch (choice?.Trim())
            {
                case null or "": return 0;
                case "1":
                    var current = settings.Mode switch { "dev" => "2", "full" => "3", _ => "1" };
                    Console.WriteLine(Ui.T("  1. Product Owner  2. Developer  3. Everything", "  1. Product Owner  2. Programista  3. Wszystko"));
                    var m = Prompt(Ui.T($"  mode [{current}]: ", $"  tryb [{current}]: "));
                    settings.Mode = (string.IsNullOrWhiteSpace(m) ? current : m.Trim()) switch { "2" => "dev", "3" => "full", _ => "po" };
                    settings.Save(SettingsPath);
                    Console.WriteLine(Ui.T($"  mode: {settings.Mode} - new Claude sessions use it", $"  tryb: {settings.Mode} - obowiązuje w nowych sesjach Claude'a"));
                    Console.WriteLine("  " + Skills.Sync(settings.Mode));
                    break;
                case "2":
                    var name = PickConnection(settings);
                    if (name is null) break;
                    Session session;
                    try { session = NewLens().For(name); }
                    catch (InvalidOperationException ex) { Console.WriteLine("  " + ex.Message); break; }
                    if (session.Config.Project is not { } project) { Console.WriteLine(Ui.T("  this connection has no default project", "  to połączenie nie ma domyślnego projektu")); break; }
                    await EnvironmentsAsync(name, session, project, interactive: true, change: true);
                    break;
                case "3":
                    await LoginAsync();
                    break;
                case "4":
                    var remove = PickConnection(settings);
                    if (remove is not null && Yes(Prompt(Ui.T($"  remove '{remove}' with its PAT? [y/N]: ", $"  usunąć '{remove}' razem z PAT-em? [t/N]: "))))
                        RemoveConnection(remove);
                    break;
                case "5":
                    await StatusAsync();
                    break;
                case "6":
                    var l = Prompt("  1. polski  2. English  3. auto (Windows): ");
                    settings.Language = l?.Trim() switch { "1" => "pl", "2" => "en", "3" => null, _ => settings.Language };
                    settings.Save(SettingsPath);
                    Ui.Polish = settings.Language == "pl" || settings.Language is null && Ui.Polish;
                    // Skill descriptions follow the language.
                    Console.WriteLine("  " + Skills.Sync(settings.Mode));
                    if (Skills.DesktopZips(Ui.Polish) is { Length: > 0 } zips) Console.WriteLine("  " + zips);
                    break;
                case "9":
                    Console.WriteLine(Ui.T("  1. auto - on demand in Claude Code, all at start in other clients (Claude Desktop)",
                                           "  1. auto - na żądanie w Claude Code, wszystkie od startu w innych klientach (Claude Desktop)"));
                    Console.WriteLine(Ui.T("  2. demand - core at start, Claude loads the other groups when the conversation needs them (fewest tokens)",
                                           "  2. demand - podstawowe na start, Claude dociąga pozostałe grupy, gdy rozmowa ich wymaga (najmniej tokenów)"));
                    Console.WriteLine(Ui.T("  3. all - every tool of the mode at start", "  3. all - wszystkie narzędzia trybu od startu"));
                    var cur = settings.ToolLoading switch { "demand" => "2", "all" => "3", _ => "1" };
                    var t = Prompt(Ui.T($"  choice [{cur}]: ", $"  wybór [{cur}]: "));
                    settings.ToolLoading = (string.IsNullOrWhiteSpace(t) ? cur : t.Trim()) switch { "2" => "demand", "3" => "all", _ => "auto" };
                    settings.Save(SettingsPath);
                    Console.WriteLine(Ui.T("  new Claude sessions use it", "  obowiązuje w nowych sesjach Claude'a"));
                    break;
                case "8":
                    var folder = Prompt(Ui.T("  folder for saved files ('default' = Downloads\\ADO Lens, Enter = keep): ",
                                             "  folder na pobrane pliki ('default' = Pobrane\\ADO Lens, Enter = bez zmian): "));
                    if (!string.IsNullOrWhiteSpace(folder))
                    {
                        settings.DownloadDir = folder.Trim().Equals("default", StringComparison.OrdinalIgnoreCase) ? null : folder.Trim().Trim('"');
                        settings.Save(SettingsPath);
                        Console.WriteLine($"  {Downloads.BaseDir(settings)}");
                    }
                    break;
                case "7":
                    var cn = PickConnection(settings);
                    if (cn is null) break;
                    var now = settings.Connections[cn].LabelLanguages;
                    Console.WriteLine(Ui.T($"  now: {(now.Count == 0 ? "all languages of the label files" : string.Join(", ", now))}",
                                           $"  teraz: {(now.Count == 0 ? "wszystkie języki plików etykiet" : string.Join(", ", now))}"));
                    var langs = Prompt(Ui.T("  languages every label must have, e.g. en-US, pl ('all' = every one, Enter = keep): ",
                                            "  języki, które musi mieć każda etykieta, np. en-US, pl ('all' = wszystkie, Enter = bez zmian): "));
                    if (!string.IsNullOrWhiteSpace(langs))
                    {
                        settings.Connections[cn].LabelLanguages = SplitLanguages(langs);
                        settings.Save(SettingsPath);
                        Console.WriteLine(Ui.T("  saved", "  zapisane"));
                    }
                    break;
            }
        }
    }

    /// <summary>"en-US, pl" → [en-US, pl]; "all" or empty → [] (every language required).</summary>
    static List<string> SplitLanguages(string text) =>
        text.Trim().Equals("all", StringComparison.OrdinalIgnoreCase) ? []
            : text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    string? PickConnection(Settings settings)
    {
        var names = settings.Connections.Keys.ToList();
        if (names.Count == 0) { Console.WriteLine(Ui.T("  no connections yet - choose 3", "  brak połączeń - wybierz 3")); return null; }
        if (names.Count == 1) return names[0];
        for (var i = 0; i < names.Count; i++) Console.WriteLine($"    {i + 1}. {names[i]}");
        var a = Prompt(Ui.T("  connection [1]: ", "  połączenie [1]: "));
        return int.TryParse(string.IsNullOrWhiteSpace(a) ? "1" : a, out var n) && n >= 1 && n <= names.Count ? names[n - 1] : null;
    }

    public async Task<int> TraceAsync()
    {
        if (Int(cl.Positional.FirstOrDefault()) is not { } id) { Console.Error.WriteLine("usage: adolens trace <work item id> [--detail summary|full]"); return 2; }
        Print(await TraceQueries.TraceAsync(NewLens(), cl.Opt("connection"), id, cl.Opt("detail"), timing: cl.Flag("timing")));
        return 0;
    }

    public async Task<int> ChangesAsync()
    {
        if (cl.Positional.Count == 0) { Console.Error.WriteLine("usage: adolens changes <523 | C523 | \"PR 482\" | sha --repo <name>> [--file <name>]"); return 2; }
        Print(await TraceQueries.ChangesAsync(NewLens(), cl.Opt("connection"), string.Join(' ', cl.Positional), cl.Opt("repo"), cl.Opt("file"), cl.Opt("detail")));
        return 0;
    }

    public async Task<int> PrAsync()
    {
        var lens = NewLens();
        if (Int(cl.Positional.FirstOrDefault()) is { } pr && cl.Opt("conflict") is { } conflict)
        {
            Print(Int(conflict) is { } n
                ? await PrConflictQueries.ShowAsync(lens, cl.Opt("connection"), pr, cl.Opt("repo"), n, cl.Opt("detail"))
                : await PrConflictQueries.ListAsync(lens, cl.Opt("connection"), pr, cl.Opt("repo")));
            return 0;
        }
        Print(Int(cl.Positional.FirstOrDefault()) is { } id
            ? await PullRequestQueries.ShowAsync(lens, cl.Opt("connection"), id, cl.Opt("repo"), cl.Opt("detail"))
            : cl.Opt("merged") is { } branch
                ? await PullRequestQueries.MergedAsync(lens, cl.Opt("connection"), cl.Opt("project"), branch, cl.Opt("repo"), cl.Opt("since"), Int(cl.Opt("top")) ?? 30)
                : await PullRequestQueries.ListAsync(lens, cl.Opt("connection"), cl.Opt("project"), cl.Opt("list")));
        return 0;
    }

    public async Task<int> PipelineAsync()
    {
        var lens = NewLens();
        if (cl.Opt("to") is { } to) lens.Settings.DownloadDir = to;
        var save = cl.Flag("save") || cl.Peek("to") is not null;
        if (cl.Flag("deployments"))
        {
            Print(await PipelineQueries.DeploymentsAsync(lens, cl.Opt("connection"), cl.Opt("project"), cl.Opt("definition"), cl.Opt("stage"), Int(cl.Opt("top")) ?? 10));
            return 0;
        }
        Print(Int(cl.Positional.FirstOrDefault()) is { } build
            ? cl.Flag("artifacts") || cl.Peek("artifact") is not null
                ? await PipelineQueries.ArtifactsAsync(lens, cl.Opt("connection"), cl.Opt("project"), build, cl.Opt("artifact"), cl.Opt("part"), save)
                : await PipelineQueries.BuildAsync(lens, cl.Opt("connection"), cl.Opt("project"), build, cl.Opt("detail"))
            : await PipelineQueries.ListAsync(lens, cl.Opt("connection"), cl.Opt("project"), cl.Opt("definition"), cl.Opt("branch"), Int(cl.Opt("top")) ?? 10));
        return 0;
    }

    public async Task<int> WikiAsync()
    {
        Print(await WikiQueries.ReadAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("wiki"),
            cl.Positional.Count > 0 ? string.Join(' ', cl.Positional) : null, cl.Opt("search"), Int(cl.Opt("depth")) ?? 2, cl.Opt("detail")));
        return 0;
    }

    /// <summary>wiki-write &lt;path&gt; --file page.md (or the markdown from standard input).</summary>
    public async Task<int> WikiWriteAsync()
    {
        if (cl.Positional.Count == 0) { Console.Error.WriteLine("usage: adolens wiki-write <path> --file <page.md> [--mode create|append|prepend|replace] [--version <v>]"); return 2; }
        var content = cl.Opt("file") is { } file ? await File.ReadAllTextAsync(file) : await Console.In.ReadToEndAsync();
        Print(await WikiQueries.WriteAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("wiki"), string.Join(' ', cl.Positional),
            content, cl.Opt("mode"), cl.Opt("version"), cl.Opt("comment")));
        return 0;
    }

    public async Task<int> SearchAsync()
    {
        if (cl.Positional.Count == 0) { Console.Error.WriteLine("usage: adolens search <text> [--scope work;wiki;code] [--top 10]"); return 2; }
        Print(await Knowledge.SearchAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), string.Join(' ', cl.Positional), cl.Opt("scope"), Int(cl.Opt("top")) ?? 10));
        return 0;
    }

    public async Task<int> AttachmentsAsync()
    {
        if (Int(cl.Positional.FirstOrDefault()) is not { } id) { Console.Error.WriteLine("usage: adolens attachments <work item id> [--file <name or number>] [--add <path> --comment <text>]"); return 2; }
        var lens = NewLens();
        if (cl.Opt("add") is { } add) { Print(await Attachments.AddAsync(lens, cl.Opt("connection"), id, add, cl.Opt("comment"))); return 0; }
        if (cl.Opt("to") is { } to) lens.Settings.DownloadDir = to;
        var (text, images) = await Attachments.ReadAsync(lens, cl.Opt("connection"), id, cl.Opt("file"), cl.Opt("detail"), cl.Opt("pages"), cl.Opt("part"),
            cl.Flag("save") || cl.Peek("to") is not null);
        Print(text);
        foreach (var i in images)
        {
            // A terminal cannot show images: they are written to the temporary folder.
            // TEMP of a remote desktop session may be gone: create it.
            Directory.CreateDirectory(Path.GetTempPath());
            var path = Path.Combine(Path.GetTempPath(), $"adolens-{id}-{Guid.NewGuid():N}"[..24] + (i.Mime == "image/jpeg" ? ".jpg" : "." + i.Mime[6..]));
            await File.WriteAllBytesAsync(path, i.Bytes);
            Console.WriteLine($"image: {path}");
        }
        return 0;
    }

    public async Task<int> ReviewAsync()
    {
        var arg = cl.Positional.Count > 0 ? string.Join(' ', cl.Positional) : null;
        var item = Int(cl.Opt("item"));
        if (arg is null && item is null) { Console.Error.WriteLine("usage: adolens review <523 | \"PR 482\" | sha --repo <r>>  or  adolens review --item <work item id>"); return 2; }
        Print(await Review.ReviewAsync(NewLens(), cl.Opt("connection"), item is null ? arg : null, item, cl.Opt("repo")));
        return 0;
    }

    public async Task<int> LabelAsync()
    {
        if (cl.Positional.Count == 0) { Console.Error.WriteLine("usage: adolens label \"<message as seen on screen>\" | @File:Id  [--branch Main]"); return 2; }
        Print(await Labels.FindAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), string.Join(' ', cl.Positional), cl.Opt("branch")));
        return 0;
    }

    public async Task<int> FileAsync()
    {
        if (cl.Positional.Count == 0) { Console.Error.WriteLine("usage: adolens file <path or file name> [--repo <r>] [--version <v>] [--part <method>] [--history]"); return 2; }
        Print(await Knowledge.FileAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), string.Join(' ', cl.Positional), cl.Opt("repo"), cl.Opt("version"),
            cl.Opt("part"), cl.Flag("history"), Int(cl.Opt("top")) ?? 15, cl.Opt("detail")));
        return 0;
    }

    public async Task<int> TestsAsync()
    {
        var ids = cl.Positional.Count > 0 && cl.Positional.All(p => WorkQueries.ParseIds(p).Count > 0) ? string.Join(';', cl.Positional) : null;
        Print(await TestCases.StatusAsync(NewLens(), cl.Opt("connection"), ids, ids is null ? cl.Positional.FirstOrDefault() : null, cl.Opt("team"), cl.Opt("detail")));
        return 0;
    }

    /// <summary>test-create &lt;id&gt; --file cases.md (or the markdown from standard input).</summary>
    public async Task<int> TestCreateAsync()
    {
        if (Int(cl.Positional.FirstOrDefault()) is not { } id) { Console.Error.WriteLine("usage: adolens test-create <work item id> --file <cases.md> [--plan <p> --suite <s>]"); return 2; }
        var cases = cl.Opt("file") is { } file ? await File.ReadAllTextAsync(file) : await Console.In.ReadToEndAsync();
        Print(await TestCases.CreateAsync(NewLens(), cl.Opt("connection"), id, cases, cl.Opt("plan"), cl.Opt("suite")));
        return 0;
    }

    public async Task<int> MetricsAsync()
    {
        Print(await BoardQueries.MetricsAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team"), Int(cl.Opt("sprints")) ?? 6));
        return 0;
    }

    public async Task<int> HealthAsync()
    {
        Print(await BoardQueries.HealthAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team")));
        return 0;
    }

    public async Task<int> ReleaseNotesAsync()
    {
        Print(await BoardQueries.ReleaseNotesAsync(NewLens(), cl.Opt("connection"), cl.Opt("project"), cl.Opt("team"),
            cl.Positional.FirstOrDefault(), cl.Opt("since"), cl.Opt("until")));
        return 0;
    }

    public async Task<int> UndoAsync()
    {
        var lens = NewLens();
        var item = cl.Opt("item") is { } it && int.TryParse(it, out var itn) ? itn : (int?)null;
        var wid = cl.Opt("id") is { } wi && int.TryParse(wi, out var win) ? win : (int?)null;
        Print(cl.Flag("list") ? Audit.List(lens, cl.Opt("connection"), 20, wid) : await Audit.UndoAsync(lens, cl.Opt("connection"), cl.Opt("confirm"), default, item, wid));
        return 0;
    }

    /// <summary>recipe list | show &lt;name&gt; | save &lt;name&gt; --file r.json | run &lt;name&gt; --param k=v [--confirm t | --yes] | delete &lt;name&gt;.</summary>
    public async Task<int> RecipeAsync()
    {
        var lens = NewLens();
        var action = cl.Positional.FirstOrDefault()?.ToLowerInvariant() ?? "list";
        var name = cl.Positional.ElementAtOrDefault(1);
        if (action != "list" && name is null) { Console.Error.WriteLine("usage: adolens recipe list | show <name> | save <name> --file <recipe.json> | run <name> [--param k=v]… [--confirm <token> | --yes] | delete <name>"); return 2; }
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (cl.Opt("param") is { } p)
        {
            var eq = p.IndexOf('=');
            if (eq <= 0) throw new ArgumentException($"--param {p}: use name=value");
            values[p[..eq].Trim()] = p[(eq + 1)..].Trim();
        }
        Print(action switch
        {
            "list" => Recipes.List(lens),
            "show" => Recipes.Show(lens, name!),
            "save" => Recipes.Save(lens, name!, cl.Opt("file") is { } f ? await File.ReadAllTextAsync(f) : await Console.In.ReadToEndAsync()),
            "delete" => Recipes.Delete(lens, name!),
            "run" => await Recipes.RunAsync(lens, cl.Opt("connection"), name!, values, cl.Opt("confirm"), cl.Flag("yes")),
            _ => throw new ArgumentException("recipe action is list, show, save, run or delete"),
        });
        return 0;
    }

    /// <summary>Raw GET for development: prints the JSON answer of an API path (read-only).</summary>
    public async Task<int> ApiAsync()
    {
        if (cl.Positional.FirstOrDefault() is not { } path) { Console.Error.WriteLine("usage: adolens api <path, e.g. _apis/projects>"); return 2; }
        var root = await NewLens().For(cl.Opt("connection")).Client.GetAsync(path.TrimStart('/'));
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(root, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    public async Task<int> StatsAsync()
    {
        if (cl.Flag("live"))
        {
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            await Usage.LiveAsync(Console.Out, cts.Token);
            return 0;
        }
        int Num(string name, int dflt) => int.TryParse(cl.Opt(name), out var n) && n > 0 ? n : dflt;
        Console.WriteLine(Usage.Report(Num("days", 7), Num("top", 10)));
        return 0;
    }

    static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static string? Prompt(string text)
    {
        if (Console.IsInputRedirected) return null;
        Console.Write(text);
        return Console.ReadLine()?.Trim();
    }

    /// <summary>Reads a line without echoing it (shows * per character).</summary>
    static string ReadSecret(string text)
    {
        Console.Write(text);
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); }
                continue;
            }
            if (!char.IsControl(key.KeyChar)) { sb.Append(key.KeyChar); Console.Write('*'); }
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
