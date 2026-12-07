// Puts the versions of the documentation site built by site-deploy.yml together into one site.
//
// Usage: MATRIX='{"include": [{"version": "12.5", "latest": true}, ...]}' \
//        dotnet run .github/site/assemble.cs -- <artifacts dir with site-<version>.tar> <output dir>
//
// - The latest version goes at the root of the output, each other version under <version>/ (each
//   was built with that base path).
// - Every page loads version-switcher.js from the root, which reads the root's versions.json.
// - In an older version, links to the site's absolute URL (menus and pages link the demo and the
//   API reference that way) are pointed at the same version, and each page whose path the latest
//   version also has names that page as its canonical URL, so search engines send readers to the
//   latest documentation.
// The repository's Directory.Build.props applies here too; this app has no package to lock.
#:property RestorePackagesWithLockFile=false

using System.Formats.Tar;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

var siteUrl = (Environment.GetEnvironmentVariable("SITE_URL") ?? "https://kryptos-fr.github.io/MarkView.Avalonia").TrimEnd('/');
var siteBasePath = (Environment.GetEnvironmentVariable("SITE_BASEPATH") ?? "/MarkView.Avalonia").TrimEnd('/');
// The folder of this file, which `dotnet run` gives file-based apps (a CallerFilePath would be
// mapped to /_/ by the deterministic build of the repository's CI).
var scriptFolder = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? throw new InvalidOperationException("Run this file with `dotnet run`.");
var switcherSource = Path.Combine(scriptFolder, "version-switcher.js");

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run assemble.cs -- <artifacts dir> <output dir>");
    return 2;
}
var artifacts = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);

var versions = JsonDocument.Parse(Environment.GetEnvironmentVariable("MATRIX") ?? throw new InvalidOperationException("MATRIX is not set."))
    .RootElement.GetProperty("include").EnumerateArray()
    .Select(v => (Version: v.GetProperty("version").GetString()!, Latest: v.GetProperty("latest").GetBoolean()))
    .OrderByDescending(v => Version.Parse(v.Version))
    .ToList();
var latest = versions.Single(v => v.Latest);
var older = versions.Where(v => !v.Latest).ToList();

if (Directory.Exists(output))
    Directory.Delete(output, recursive: true);
Directory.CreateDirectory(output);
TarFile.ExtractToDirectory(Path.Combine(artifacts, $"site-{latest.Version}.tar"), output, overwriteFiles: false);
foreach (var (version, _) in older)
{
    var target = Path.Combine(output, version);
    if (Path.Exists(target))
    {
        Console.Error.WriteLine($"The latest version already has {version}/: rename it or drop that version.");
        return 1;
    }
    Directory.CreateDirectory(target);
    TarFile.ExtractToDirectory(Path.Combine(artifacts, $"site-{version}.tar"), target, overwriteFiles: false);
    // Only the root's robots.txt and sitemap.xml count; the latest version's sitemap is enough.
    File.Delete(Path.Combine(target, "robots.txt"));
    File.Delete(Path.Combine(target, "sitemap.xml"));
}

var switcher = $"<script src=\"{siteBasePath}/version-switcher.js\" defer></script>\n";
var olderFolders = older.Select(v => v.Version).ToHashSet();
var latestPages = new HashSet<string>();
foreach (var (path, relative) in Pages(output, olderFolders))
{
    File.WriteAllText(path, InsertInHead(File.ReadAllText(path), switcher));
    latestPages.Add(PageUrl(relative));
}

var absoluteLink = new Regex("href=\"" + Regex.Escape(siteUrl) + "(?=[/\"#?])/?");
foreach (var (version, _) in older)
{
    var versionBase = $"href=\"{siteBasePath}/{version}/";
    foreach (var (path, relative) in Pages(Path.Combine(output, version), []))
    {
        var text = absoluteLink.Replace(File.ReadAllText(path), versionBase);
        var tags = switcher;
        var url = PageUrl(relative);
        if (latestPages.Contains(url))
            tags = $"<link rel=\"canonical\" href=\"{WebUtility.HtmlEncode($"{siteUrl}/{url}")}\">\n" + tags;
        File.WriteAllText(path, InsertInHead(text, tags));
    }
}

var manifest = versions.Select(v => (v.Version, Path: v.Latest ? $"{siteBasePath}/" : $"{siteBasePath}/{v.Version}/", v.Latest)).ToList();
using (var stream = File.Create(Path.Combine(output, "versions.json")))
using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
{
    json.WriteStartArray();
    foreach (var (version, path, isLatest) in manifest)
    {
        json.WriteStartObject();
        json.WriteString("version", version);
        json.WriteString("path", path);
        json.WriteBoolean("latest", isLatest);
        json.WriteEndObject();
    }
    json.WriteEndArray();
    json.Flush();
    stream.WriteByte((byte)'\n');
}
File.Copy(switcherSource, Path.Combine(output, "version-switcher.js"));
Console.WriteLine("Assembled " + string.Join(", ", manifest.Select(m => $"{m.Version} at {m.Path}")));
return 0;

// The site's pages, with their path relative to root ('/' separators), leaving out the demo and
// the folders given.
static IEnumerable<(string Path, string Relative)> Pages(string root, HashSet<string> skip)
{
    foreach (var path in Directory.EnumerateFiles(root, "*.html", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        var first = relative.Split('/')[0];
        if (first == "demo" || skip.Contains(first))
            continue;
        yield return (path, relative);
    }
}

// The URL Lunet gives a page: guides/math/index.html is guides/math, index.html is the root ("").
static string PageUrl(string relative) =>
    relative == "index.html" ? "" : relative.EndsWith("/index.html", StringComparison.Ordinal) ? relative[..^"/index.html".Length] : relative;

static string InsertInHead(string text, string tags)
{
    var index = text.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
    return index < 0 ? text : text.Insert(index, tags);
}
