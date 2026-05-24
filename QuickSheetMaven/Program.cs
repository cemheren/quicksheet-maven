using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace QuickSheetMaven;

class Program
{
    static readonly HttpClient Http = new();
    static readonly Dictionary<string, (string[] lines, DateTime fetched)> Cache = new();
    static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);
    static string? _activationId;
    static int _anchorRow, _anchorCol;

    static async Task Main()
    {
        Http.DefaultRequestHeaders.Add("User-Agent", "QuickSheetMaven/1.0");
        string? line;
        Task? pendingTask = null;
        while ((line = Console.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var type = root.TryGetProperty("type", out var t) ? t.GetString() : "";
                switch (type)
                {
                    case "init":
                        Console.WriteLine("{\"type\":\"register\",\"prefix\":\"mvn\"}");
                        break;
                    case "activate":
                        _activationId = root.TryGetProperty("id", out var id) ? id.GetString() : null;
                        var anchor = root.TryGetProperty("anchor", out var a) ? a : default;
                        _anchorRow = anchor.TryGetProperty("row", out var ar) ? ar.GetInt32() : 0;
                        _anchorCol = anchor.TryGetProperty("col", out var ac) ? ac.GetInt32() : 0;
                        var paramsEl = root.TryGetProperty("params", out var p) ? p : default;
                        string query = "";
                        if (paramsEl.ValueKind == JsonValueKind.Array && paramsEl.GetArrayLength() > 0)
                            query = paramsEl[0].GetString() ?? "";
                        else if (root.TryGetProperty("value", out var v))
                            query = v.GetString() ?? "";
                        if (query.StartsWith("mvn:", StringComparison.OrdinalIgnoreCase))
                            query = query.Substring(4).Trim();
                        // Capture for closure
                        string q = query;
                        pendingTask = HandleQuery(q);
                        break;
                }
            }
            catch { }
        }
        if (pendingTask != null)
            await pendingTask;
    }

    static async Task HandleQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            WriteCells(new[] { "Usage: mvn: groupId:artifactId  or  mvn: search <term>" });
            return;
        }

        try
        {
            string[] lines;
            if (query.StartsWith("search ", StringComparison.OrdinalIgnoreCase))
                lines = await SearchPackages(query.Substring(7).Trim());
            else
                lines = await LookupPackage(query.Trim());
            WriteCells(lines);
        }
        catch (Exception ex)
        {
            WriteCells(new[] { $"Error: {ex.Message}" });
        }
    }

    static async Task<string[]> LookupPackage(string coord)
    {
        if (Cache.TryGetValue(coord, out var cached) && DateTime.UtcNow - cached.fetched < CacheTtl)
            return cached.lines;

        string group, artifact;
        var sep = coord.Contains(':') ? ':' : '/';
        var parts = coord.Split(sep, 2);
        if (parts.Length == 2)
        {
            group = parts[0].Trim();
            artifact = parts[1].Trim();
        }
        else
        {
            return await SearchPackages(coord);
        }

        string url = $"https://search.maven.org/solrsearch/select?q=g:{Uri.EscapeDataString(group)}+AND+a:{Uri.EscapeDataString(artifact)}&rows=1&wt=json";
        var json = await Http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);
        var response = doc.RootElement.GetProperty("response");
        int numFound = response.GetProperty("numFound").GetInt32();
        if (numFound == 0)
            return new[] { $"Not found: {coord}" };

        var docs = response.GetProperty("docs");
        if (docs.GetArrayLength() == 0)
            return new[] { "No results returned" };

        var pkg = docs[0];
        string g = pkg.TryGetProperty("g", out var gv) ? gv.GetString() ?? "" : group;
        string a = pkg.TryGetProperty("a", out var av) ? av.GetString() ?? "" : artifact;
        string latestVersion = pkg.TryGetProperty("latestVersion", out var lv) ? lv.GetString() ?? "?" : "?";
        string versionCount = pkg.TryGetProperty("versionCount", out var vc) ? vc.GetInt32().ToString() : "?";
        string timestamp = "";
        if (pkg.TryGetProperty("timestamp", out var ts))
        {
            var dt = DateTimeOffset.FromUnixTimeMilliseconds(ts.GetInt64());
            timestamp = dt.ToString("yyyy-MM-dd");
        }

        string packaging = "";
        try
        {
            string detailUrl = $"https://search.maven.org/solrsearch/select?q=g:{Uri.EscapeDataString(g)}+AND+a:{Uri.EscapeDataString(a)}+AND+v:{Uri.EscapeDataString(latestVersion)}&rows=1&wt=json";
            var detailJson = await Http.GetStringAsync(detailUrl);
            using var detailDoc = JsonDocument.Parse(detailJson);
            var detailDocs = detailDoc.RootElement.GetProperty("response").GetProperty("docs");
            if (detailDocs.GetArrayLength() > 0)
            {
                var detail = detailDocs[0];
                if (detail.TryGetProperty("p", out var pack)) packaging = pack.GetString() ?? "";
            }
        }
        catch { }

        var lines = new List<string>
        {
            $"📦 {g}:{a}",
            $"Version:    {latestVersion}",
            $"Versions:   {versionCount} total",
            $"Published:  {timestamp}",
        };
        if (!string.IsNullOrEmpty(packaging)) lines.Add($"Packaging:  {packaging}");
        lines.Add($"");
        lines.Add($"Maven:");
        lines.Add($"  <dependency>");
        lines.Add($"    <groupId>{g}</groupId>");
        lines.Add($"    <artifactId>{a}</artifactId>");
        lines.Add($"    <version>{latestVersion}</version>");
        lines.Add($"  </dependency>");
        lines.Add($"");
        lines.Add($"Gradle:");
        lines.Add($"  implementation '{g}:{a}:{latestVersion}'");

        var result = lines.ToArray();
        Cache[coord] = (result, DateTime.UtcNow);
        return result;
    }

    static async Task<string[]> SearchPackages(string term)
    {
        string cacheKey = $"search:{term}";
        if (Cache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.fetched < CacheTtl)
            return cached.lines;

        string url = $"https://search.maven.org/solrsearch/select?q={Uri.EscapeDataString(term)}&rows=8&wt=json";
        var json = await Http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(json);
        var response = doc.RootElement.GetProperty("response");
        int numFound = response.GetProperty("numFound").GetInt32();
        var docs = response.GetProperty("docs");

        var lines = new List<string> { $"Maven Central: \"{term}\" ({numFound} found)" };
        lines.Add("");

        int count = Math.Min(8, docs.GetArrayLength());
        for (int i = 0; i < count; i++)
        {
            var pkg = docs[i];
            string g = pkg.TryGetProperty("g", out var gv) ? gv.GetString() ?? "" : "";
            string a = pkg.TryGetProperty("a", out var av) ? av.GetString() ?? "" : "";
            string ver = pkg.TryGetProperty("latestVersion", out var lv) ? lv.GetString() ?? "" : "";
            lines.Add($"{g}:{a}  v{ver}");
        }

        var result = lines.ToArray();
        Cache[cacheKey] = (result, DateTime.UtcNow);
        return result;
    }

    static void WriteCells(string[] lines)
    {
        if (_activationId == null) return;
        var cells = new List<object>();
        for (int i = 0; i < lines.Length; i++)
            cells.Add(new { r = _anchorRow + i, c = _anchorCol, v = lines[i] });

        var msg = JsonSerializer.Serialize(new
        {
            type = "write",
            id = _activationId,
            cells
        });
        Console.WriteLine(msg);
    }
}
