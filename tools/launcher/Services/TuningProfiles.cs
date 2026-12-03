using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JaxeLauncher.Services;

internal sealed record TuningSettings(int Version, string Profile, Dictionary<string, string> Custom);
internal sealed record TuningOption(string Key, string Label, string Evidence, string[] Values, string[]? ValueLabels = null);

internal static class TuningProfiles
{
    public const string Legacy = "Existing launcher settings";
    public const string Upstream = "Upstream Default";
    public const string Balanced = "RX 6800 Balanced";
    public const string DirectUploads = "RX 6800 Direct Uploads (Experimental)";
    public const string AdaptiveUploads = "RX 6800 Adaptive Direct Uploads (Experimental)";
    public const string Quality = "Maximum Quality";
    public const string Performance = "Maximum Performance";
    public const string Custom = "Custom";
    public const string Console = "console";

    public static readonly string[] Names = [Legacy, Upstream, Balanced, DirectUploads, AdaptiveUploads, Quality, Performance, Custom];

    public static readonly TuningOption[] Options =
    [
        new(Console, "Console profile", "Verified CLI option. The title decides what the emulated hardware changes.", ["series-x", "series-s"]),
        new("JAXE_OUTPUT", "Output resolution", "Experimental. Applies only when the title's resolution patch matches.", ["1280x720", "1664x936", "1920x1080", "2560x1440", "3840x2160"]),
        new("JAXE_RENDER_SCALE", "Internal scale (title upscaler)", "Experimental. Requires explicitly selecting title upscaler (6).", ["0.5", "0.6", "0.67", "0.75", "0.85", "1"]),
        new("JAXE_UPSCALER", "Title (6) / FidelityFX (7)", "Experimental. Byte-guarded title renderer selector.", ["6", "7"]),
        new("JAXE_FSR_PC", "PC FidelityFX provider", "Verified engine switch. FidelityFX needs the host SDK binaries.", ["0", "1"]),
        new("JAXE_FFX_SCALE", "Internal scale (FidelityFX)", "Experimental. Requires Series S with FidelityFX (7). The known-crashing 0.5 value is omitted.", ["0.67", "0.75", "0.85", "1"]),
        new("JAXE_FSR_VERSION", "Require FSR 3.1", "Verified provider option. Default uses the best mode offered by the driver.", ["3"]),
        new("JAXE_TEXTURE_MAX", "Streamed texture mip cap (px)", "Verified engine switch. 0 uncaps. Default adapts to VRAM pressure.", ["512", "1024", "2048", "4096", "0"]),
        new("JAXE_BVH_BUILDER", "Ray tracing: software BVH builder", "Experimental builder path. The title controls use of ray tracing.", ["0", "1"]),
        new("JAXE_FIDELITYFX_FRAMEGEN", "FSR 3 frame generation", "Verified with FidelityFX (7) and the PC provider. Benchmark recording forces it off.", ["0", "1"]),
        new("JAXE_VSYNC", "VSync", "Verified presentation switch.", ["0", "1"]),
        new("JAXE_ALLOW_TEARING", "Allow tearing", "Verified presentation switch. Effective with VSync off and DXGI support.", ["0", "1"]),
        new("JAXE_PIPELINE_WORKERS", "Shader pipeline workers", "Verified engine switch. Default scales with available CPUs.", ["2", "4", "6", "8", "10", "12", "16"]),
        new("JAXE_LIBRARY", "Host pipeline cache", "Verified D3D12 pipeline library switch.", ["0", "1"]),
        new("JAXE_PIPELINE_BOOK", "Record pipelines for Warm Shaders", "Verified engine switch. The warm command consumes the pipeline book.", ["0", "1"]),
        new("JAXE_THIN_THREADS", "Command-list translation workers", "Verified engine switch. An explicit count enables parallel translation.", ["2", "4", "6", "8", "12", "16"]),
        new("JAXE_WINDOWS_BAR_MB", "Direct Uploads (Resizable BAR)",
            "Experimental. Default uses the engine's VRAM policy. Off disables mapped upload windows. 1 GiB sets a cap and requires D3D12 GPU upload heap support. Adaptive adjusts new allocations to current VRAM headroom. Check the run log for actual use.",
            ["0", "1024", "adaptive"], ["Off", "1 GiB", "Adaptive"]),
        new("JAXE_RESOURCE_CAPTURE", "Record resource and pipeline activity",
            "Experimental. Adds resource transfer and pipeline request totals to the engine log.", ["0", "1"]),
        new("JAXE_RESOURCE_PLACEMENT", "Choose upload placement from usage",
            "Experimental. Reconsiders retired title windows when recreated. Uses Adaptive Direct Uploads when no cap is set.", ["0", "1"]),
        new("JAXE_LAND_SKIP", "Reuse completed readback ranges",
            "Experimental. Skip a relay readback when an earlier completed fetch covers the requested bytes.", ["0", "1"]),
        new("JAXE_UP_QUEUE", "Asynchronous upload copy queue", "Experimental. GPU and workload determine the effect.", ["0", "1"]),
        new("JAXE_UPLOAD_PRIORITY", "Prioritize texture uploads",
            "Experimental. On enables Upload Ahead and advances textures with a waiting draw list. Off keeps FIFO.", ["0", "1"]),
        new("JAXE_UPLOAD_AHEAD", "Upload ahead of first draw", "Experimental. GPU and workload determine the effect.", ["0", "1"])
    ];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static TuningSettings Default => new(1, Legacy, []);

    public static Dictionary<string, string> Effective(string profile, Dictionary<string, string> custom) =>
        profile switch
        {
            Balanced or DirectUploads or AdaptiveUploads => BalancedSettings(profile),
            Quality => new()
            {
                [Console] = "series-x", ["JAXE_OUTPUT"] = "2560x1440",
                ["JAXE_UPSCALER"] = "6", ["JAXE_RENDER_SCALE"] = "1",
                ["JAXE_TEXTURE_MAX"] = "4096", ["JAXE_PIPELINE_BOOK"] = "1"
            },
            Performance => new()
            {
                [Console] = "series-s", ["JAXE_OUTPUT"] = "1920x1080",
                ["JAXE_UPSCALER"] = "6", ["JAXE_TEXTURE_MAX"] = "1024", ["JAXE_PIPELINE_WORKERS"] = "4",
                ["JAXE_THIN_THREADS"] = "8", ["JAXE_UP_QUEUE"] = "1", ["JAXE_UPLOAD_AHEAD"] = "1",
                ["JAXE_PIPELINE_BOOK"] = "1"
            },
            Custom => new(custom),
            _ => []
        };

    private static Dictionary<string, string> BalancedSettings(string profile)
    {
        var settings = new Dictionary<string, string>
        {
            [Console] = "series-s", ["JAXE_OUTPUT"] = "2560x1440",
            ["JAXE_UPSCALER"] = "6", ["JAXE_TEXTURE_MAX"] = "2048", ["JAXE_PIPELINE_WORKERS"] = "4",
            ["JAXE_THIN_THREADS"] = "8", ["JAXE_PIPELINE_BOOK"] = "1"
        };
        if (profile == DirectUploads)
            settings["JAXE_WINDOWS_BAR_MB"] = "1024";
        if (profile == AdaptiveUploads)
            settings["JAXE_WINDOWS_BAR_MB"] = "adaptive";
        return settings;
    }

    public static TuningSettings Load(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 64 * 1024)
            throw new InvalidDataException("Tuning configuration is larger than 64 KB.");
        var settings = JsonSerializer.Deserialize<TuningSettings>(file, Json)
            ?? throw new InvalidDataException("Tuning configuration is empty.");
        Validate(settings);
        return settings;
    }

    public static void Save(string path, TuningSettings settings)
    {
        Validate(settings);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Validate(TuningSettings settings)
    {
        if (settings.Version != 1 || !Names.Contains(settings.Profile) || settings.Custom is null)
            throw new InvalidDataException("Expected a version 1 Jaxe-Tuning profile.");
        foreach (var (key, value) in settings.Custom)
        {
            var option = Options.FirstOrDefault(o => o.Key == key);
            if (option is null || !option.Values.Contains(value))
                throw new InvalidDataException($"Unsupported tuning setting or value: {key}.");
        }
        var values = settings.Custom;
        if (values.GetValueOrDefault("JAXE_UPLOAD_PRIORITY") == "1" && values.GetValueOrDefault("JAXE_UPLOAD_AHEAD") == "0")
            throw new InvalidDataException("Texture upload priority requires Upload Ahead.");
        var upscaler = values.GetValueOrDefault("JAXE_UPSCALER");
        if (values.ContainsKey("JAXE_RENDER_SCALE") && upscaler != "6")
            throw new InvalidDataException("Title render scale requires the title upscaler (6).");
        if (values.ContainsKey("JAXE_FFX_SCALE") && (upscaler != "7" || values.GetValueOrDefault(Console) != "series-s"))
            throw new InvalidDataException("FidelityFX render scale requires Series S with FidelityFX (7).");
        if ((values.GetValueOrDefault("JAXE_FIDELITYFX_FRAMEGEN") == "1" || values.ContainsKey("JAXE_FSR_VERSION"))
            && values.GetValueOrDefault("JAXE_FSR_PC") != "1")
            throw new InvalidDataException("FSR version and frame generation require the PC FidelityFX provider.");
        if (values.GetValueOrDefault("JAXE_FIDELITYFX_FRAMEGEN") == "1" && upscaler != "7")
            throw new InvalidDataException("Frame generation requires the FidelityFX upscaler (7).");
    }

    public static Dictionary<string, string> BuildEnvironment(string rootDir, string gameDir, TuningSettings settings)
    {
        var env = Effective(settings.Profile, settings.Custom);
        env.Remove(Console);
        env["JAXE_GAME_DIR"] = gameDir;
        env["JAXE_CACHE_DIR"] = Path.Combine(rootDir, "cache");
        env["JAXE_DATA_DIR"] = Path.Combine(rootDir, "data");
        env["JAXE_FIDELITYFX_DIR"] = Path.Combine(rootDir, "fidelityfx");
        env["JAXE_LOG"] = "info";
        env["JAXE_LOG_FILE"] = Path.Combine(rootDir, "logs", "last_run.log");
        if (env.ContainsKey("JAXE_THIN_THREADS"))
            env["JAXE_THIN"] = "1";
        if (env.GetValueOrDefault("JAXE_UPLOAD_PRIORITY") == "1")
            env["JAXE_UPLOAD_AHEAD"] = "1";
        if (env.GetValueOrDefault("JAXE_RESOURCE_PLACEMENT") == "1")
            env.TryAdd("JAXE_WINDOWS_BAR_MB", "adaptive");
        return env;
    }
}
