using System.Globalization;
using JaxeLauncher.Services;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
var root = Directory.CreateTempSubdirectory("jaxe-tuning-");
try
{
    var profilePath = Path.Combine(root.FullName, "profile.json");
    var custom = new TuningSettings(1, TuningProfiles.Custom, new()
    {
        [TuningProfiles.Console] = "series-x",
        ["JAXE_UPSCALER"] = "6",
        ["JAXE_RENDER_SCALE"] = "0.75",
        ["JAXE_THIN_THREADS"] = "8"
    });
    TuningProfiles.Save(profilePath, custom);
    var read = TuningProfiles.Load(profilePath);
    Require(read.Profile == custom.Profile && read.Custom.SequenceEqual(custom.Custom), "custom profile round trip");
    var env = TuningProfiles.BuildEnvironment(root.FullName, "title", read);
    Require(!env.ContainsKey(TuningProfiles.Console) && env["JAXE_RENDER_SCALE"] == "0.75"
        && env["JAXE_THIN"] == "1", "command-line separation and worker prerequisite");
    var upstream = read with { Profile = TuningProfiles.Upstream };
    TuningProfiles.Save(profilePath, upstream);
    Require(TuningProfiles.Load(profilePath).Custom.Count == 4, "restore retains saved custom profile");
    Require(!TuningProfiles.BuildEnvironment(root.FullName, "title", upstream).ContainsKey("JAXE_RENDER_SCALE"),
        "upstream launches without tuning overrides");

    const string directUploads = "JAXE_WINDOWS_BAR_MB";
    Require(!env.ContainsKey(directUploads), "default direct uploads use engine policy");
    var directPreset = upstream with { Profile = TuningProfiles.DirectUploads };
    TuningProfiles.Save(profilePath, directPreset);
    var presetEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", TuningProfiles.Load(profilePath));
    Require(presetEnv.Remove(directUploads, out var cap) && cap == "1024", "direct uploads preset cap");
    var balancedEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", upstream with { Profile = TuningProfiles.Balanced });
    Require(presetEnv.OrderBy(pair => pair.Key).SequenceEqual(balancedEnv.OrderBy(pair => pair.Key)),
        "direct uploads preset otherwise matches balanced");
    var adaptive = upstream with { Profile = TuningProfiles.AdaptiveUploads };
    TuningProfiles.Save(profilePath, adaptive);
    var adaptiveEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", TuningProfiles.Load(profilePath));
    Require(adaptiveEnv.Remove(directUploads, out var mode) && mode == "adaptive", "adaptive upload preset");
    Require(adaptiveEnv.OrderBy(pair => pair.Key).SequenceEqual(balancedEnv.OrderBy(pair => pair.Key)),
        "adaptive preset otherwise matches balanced");
    foreach (var limit in new[] { "0", "1024", "adaptive" })
    {
        var uploadProfile = custom with { Custom = new(custom.Custom) { [directUploads] = limit } };
        TuningProfiles.Save(profilePath, uploadProfile);
        var uploadEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", TuningProfiles.Load(profilePath));
        Require(uploadEnv[directUploads] == limit, "direct upload cap persists and reaches runtime");
    }
    TuningProfiles.Save(profilePath, upstream);

    var priorityProfile = custom with { Custom = new(custom.Custom) { ["JAXE_UPLOAD_PRIORITY"] = "1" } };
    TuningProfiles.Save(profilePath, priorityProfile);
    var priorityEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", TuningProfiles.Load(profilePath));
    Require(priorityEnv["JAXE_UPLOAD_PRIORITY"] == "1" && priorityEnv["JAXE_UPLOAD_AHEAD"] == "1",
        "upload priority survives import and enables its prerequisite");
    TuningProfiles.Save(profilePath, upstream);

    var resourceProfile = custom with
    {
        Custom = new(custom.Custom)
        {
            ["JAXE_RESOURCE_CAPTURE"] = "1",
            ["JAXE_RESOURCE_PLACEMENT"] = "1",
            ["JAXE_LAND_SKIP"] = "1"
        }
    };
    TuningProfiles.Save(profilePath, resourceProfile);
    var resourceEnv = TuningProfiles.BuildEnvironment(root.FullName, "title", TuningProfiles.Load(profilePath));
    Require(resourceEnv["JAXE_RESOURCE_CAPTURE"] == "1" && resourceEnv["JAXE_LAND_SKIP"] == "1"
        && resourceEnv["JAXE_RESOURCE_PLACEMENT"] == "1" && resourceEnv[directUploads] == "adaptive",
        "resource tuning persists and uses adaptive uploads by default");
    resourceProfile.Custom[directUploads] = "0";
    Require(TuningProfiles.BuildEnvironment(root.FullName, "title", resourceProfile)[directUploads] == "0",
        "history placement respects explicitly disabled direct uploads");
    TuningProfiles.Save(profilePath, upstream);

    foreach (var values in new Dictionary<string, string>[]
    {
        new() { ["JAXE_UPLOAD_PRIORITY"] = "1", ["JAXE_UPLOAD_AHEAD"] = "0" },
        new() { ["JAXE_LOG_FILE"] = "arbitrary" },
        new() { [directUploads] = "2048" },
        new() { ["JAXE_TEXTURE_MAX"] = "unexpected" },
        new() { ["JAXE_RENDER_SCALE"] = "0.75" },
        new() { [TuningProfiles.Console] = "series-s", ["JAXE_UPSCALER"] = "7", ["JAXE_FFX_SCALE"] = "0.5" },
        new() { ["JAXE_UPSCALER"] = "6", ["JAXE_FSR_PC"] = "1", ["JAXE_FIDELITYFX_FRAMEGEN"] = "1" }
    })
        Reject<InvalidDataException>(() => TuningProfiles.Save(profilePath, custom with { Custom = values }));
    Require(TuningProfiles.Load(profilePath).Profile == TuningProfiles.Upstream, "invalid saves preserve active profile");

    File.WriteAllText(profilePath, """{"Version":1,"Profile":"Custom","Custom":{},"Unknown":true}""");
    Reject<System.Text.Json.JsonException>(() => TuningProfiles.Load(profilePath));

    var csv = Path.Combine(root.FullName, "frames.csv");
    File.WriteAllLines(csv, new[] { "elapsed_s,dt_ms,draws" }
        .Concat(Enumerable.Range(1, 400).Select(i => FormattableString.Invariant($"{i / 40.0:F3},25.000,200"))));
    var stats = FrameBenchmark.Read(csv, 2, 5);
    Require(stats.Frames == 200 && stats.Fps == 40 && stats.P95Ms == 25 && stats.P99Ms == 25, "fixed-window stats");
    Reject<InvalidDataException>(() => FrameBenchmark.Read(csv, 7, 5));
    Reject<ArgumentException>(() => FrameBenchmark.Read(csv, double.NaN, 5));

    File.WriteAllText(csv, "elapsed_s,dt_ms,draws\n2.500,1,0\n1.500,1,0\n");
    Reject<InvalidDataException>(() => FrameBenchmark.Read(csv, 0, 5));
    Console.WriteLine("Launcher tuning and frame benchmark checks passed.");
}
finally
{
    root.Delete(recursive: true);
}

static void Require(bool passed, string check)
{
    if (!passed)
        throw new InvalidOperationException($"Check failed: {check}");
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
