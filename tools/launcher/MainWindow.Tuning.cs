using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using JaxeLauncher.Services;
using Microsoft.Win32;

namespace JaxeLauncher;

public partial class MainWindow
{
    private const string ProfileFilter = "Jaxe-Tuning JSON (*.json)|*.json";
    private readonly Dictionary<string, ComboBox> _tuningControls = [];
    private TuningSettings _tuning = TuningProfiles.Default;
    private Dictionary<string, string> _customTuningDraft = [];
    private bool _launching;

    private string TuningPath => Path.Combine(_rootDir, "jaxe-tuning.json");

    private void InitializeTuning()
    {
        foreach (var option in TuningProfiles.Options)
        {
            var control = new ComboBox { Margin = new Thickness(0, 0, 0, 2), SelectedValuePath = "Tag" };
            control.Items.Add(new ComboBoxItem { Content = "Default", Tag = "" });
            bool toggle = option.Values.SequenceEqual(new[] { "0", "1" });
            for (int i = 0; i < option.Values.Length; i++)
            {
                var value = option.Values[i];
                var label = option.ValueLabels?[i] ?? (toggle ? (value == "1" ? "On" : "Off") : value);
                control.Items.Add(new ComboBoxItem { Content = label, Tag = value });
            }
            System.Windows.Automation.AutomationProperties.SetName(control, option.Label);
            System.Windows.Automation.AutomationProperties.SetHelpText(control, option.Evidence);
            var title = new Label { Content = option.Label, Target = control };
            title.SetResourceReference(ForegroundProperty, "TextPrimary");
            TuningOptions.Children.Add(title);
            TuningOptions.Children.Add(control);
            TuningOptions.Children.Add(new TextBlock
            {
                Text = option.Evidence,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 5)
            });
            _tuningControls.Add(option.Key, control);
        }

        try
        {
            if (File.Exists(TuningPath))
                _tuning = TuningProfiles.Load(TuningPath);
        }
        catch (Exception ex)
        {
            TxtTuningStatus.Text = $"Could not load tuning profile. Using existing launcher settings. {ex.Message}";
        }

        _customTuningDraft = new(_tuning.Custom);
        CmbHomePreset.ItemsSource = TuningProfiles.Names;
        CmbTuningProfile.ItemsSource = TuningProfiles.Names;
        CmbTuningProfile.SelectedItem = _tuning.Profile;
        ShowActiveTuning();
    }

    private void TuningProfile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (e.RemovedItems.Contains(TuningProfiles.Custom))
            _customTuningDraft = ReadTuningControls();
        PopulateTuningControls();
    }

    private void PopulateTuningControls()
    {
        if (CmbTuningProfile.SelectedItem is not string profile)
            return;
        var effective = TuningProfiles.Effective(profile, _customTuningDraft);
        foreach (var (key, control) in _tuningControls)
        {
            control.SelectedValue = effective.GetValueOrDefault(key, "");
            control.IsEnabled = profile == TuningProfiles.Custom;
        }
        BtnEditTuning.IsEnabled = profile != TuningProfiles.Custom && profile != TuningProfiles.Legacy;
    }

    private Dictionary<string, string> ReadTuningControls() =>
        _tuningControls.Where(row => row.Value.SelectedIndex > 0)
            .ToDictionary(row => row.Key, row => (string)row.Value.SelectedValue);

    private TuningSettings SelectedTuning()
    {
        var profile = (string)CmbTuningProfile.SelectedItem;
        return new(1, profile, profile == TuningProfiles.Custom ? ReadTuningControls() : new(_tuning.Custom));
    }

    private void EditTuning_Click(object sender, RoutedEventArgs e)
    {
        _customTuningDraft = ReadTuningControls();
        CmbTuningProfile.SelectedItem = TuningProfiles.Custom;
    }

    private void SaveAndApplyTuning(TuningSettings settings)
    {
        TuningProfiles.Save(TuningPath, settings);
        _tuning = settings;
        CmbTuningProfile.SelectedItem = settings.Profile;
        _customTuningDraft = new(settings.Custom);
        PopulateTuningControls();
        ShowActiveTuning();
        ValidateHomeState();
        TxtTuningStatus.Text = $"Applied {settings.Profile}. Changes take effect on the next launch.";
    }

    private Services.ValidationResult ValidateLaunchRuntime()
    {
        if (_tuning.Profile == TuningProfiles.Legacy)
            return ConfigStore.ValidateRuntimeFolder(_rootDir);

        var options = TuningProfiles.Effective(_tuning.Profile, _tuning.Custom);
        return ConfigStore.ValidateRuntimeFolder(_rootDir,
            requireFidelityFx: options.GetValueOrDefault("JAXE_FSR_PC") == "1",
            requireAgility: !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000));
    }

    private void ShowActiveTuning()
    {
        CmbHomePreset.SelectedItem = _tuning.Profile;
        bool legacy = _tuning.Profile == TuningProfiles.Legacy;
        CmbProfile.IsEnabled = legacy;
        ChkFrameGen.IsEnabled = legacy;
        ChkSkipIntro.IsEnabled = legacy;
        TxtActiveTuning.Text = legacy
            ? "Uses the performance profile and existing customizer."
            : "Choose Existing launcher settings to use the performance profile, frame generation and intro controls below.";
    }

    private void ApplyTuning_Click(object sender, RoutedEventArgs e) =>
        RunTuningAction(() => SaveAndApplyTuning(SelectedTuning()));

    private void HomePreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (CmbHomePreset.SelectedItem is not string profile || profile == _tuning.Profile)
            return;

        try
        {
            SaveAndApplyTuning(_tuning with { Profile = profile });
        }
        catch (Exception ex)
        {
            ShowActiveTuning();
            TxtActiveTuning.Text = $"Could not change the launch preset. {ex.Message}";
        }
    }

    private void RestoreTuning_Click(object sender, RoutedEventArgs e) =>
        RunTuningAction(() => SaveAndApplyTuning(_tuning with { Profile = TuningProfiles.Upstream }));

    private void ImportTuning_Click(object sender, RoutedEventArgs e) => RunTuningAction(() =>
    {
        var dialog = new OpenFileDialog { Filter = ProfileFilter, Title = "Import and apply a tuning profile" };
        if (dialog.ShowDialog(this) == true)
            SaveAndApplyTuning(TuningProfiles.Load(dialog.FileName));
    });

    private void ExportTuning_Click(object sender, RoutedEventArgs e) => RunTuningAction(() =>
    {
        var dialog = new SaveFileDialog { Filter = ProfileFilter, FileName = "jaxe-tuning-profile.json" };
        if (dialog.ShowDialog(this) == true)
        {
            TuningProfiles.Save(dialog.FileName, SelectedTuning());
            TxtTuningStatus.Text = $"Exported {dialog.FileName}";
        }
    });

    private void RunTuningAction(Action action)
    {
        try { action(); }
        catch (Exception ex) { TxtTuningStatus.Text = ex.Message; }
    }

    private (string Csv, string Log) PrepareBenchmark(Dictionary<string, string> env, string console, string profile)
    {
        var dir = Path.Combine(_rootDir, "logs", "benchmarks");
        Directory.CreateDirectory(dir);
        var prefix = Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N")[..8]);
        env["JAXE_FIDELITYFX_FRAMEGEN"] = "0";
        env["JAXE_FRAME_TIMES_FILE"] = prefix + ".csv";
        env["JAXE_LOG_FILE"] = prefix + ".log";
        var switches = env.Where(pair => !pair.Key.EndsWith("_DIR", StringComparison.Ordinal)
            && !pair.Key.EndsWith("_FILE", StringComparison.Ordinal))
            .OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value);
        File.WriteAllText(prefix + ".json", JsonSerializer.Serialize(new
        {
            Profile = profile, Console = console, RuntimeSha256 = _wave.RuntimeSha256, Switches = switches
        }, new JsonSerializerOptions { WriteIndented = true }));
        TxtBenchmarkResult.Text = $"Recording to {prefix}.csv";
        return (prefix + ".csv", prefix + ".log");
    }

    private void FinishBenchmark(string csv, string log, int exitCode)
    {
        var result = File.Exists(csv)
            ? $"Recording saved to {csv}"
            : "The runtime produced no frame-time CSV. Check the run log and runtime version.";
        if (exitCode != 0)
            result += $" The runtime exited with code {exitCode}.";
        if (File.Exists(log))
        {
            result += $" Run log: {log}";
            try { File.Copy(log, Path.Combine(_rootDir, "logs", "last_run.log"), overwrite: true); }
            catch (IOException ex) { result += $" Could not update last_run.log. {ex.Message}"; }
            catch (UnauthorizedAccessException ex) { result += $" Could not update last_run.log. {ex.Message}"; }
        }
        TxtBenchmarkResult.Text = result;
        TxtLaunchStatus.Text += " See Advanced Tuning for recording details.";
    }

    private async void CompareRuns_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!double.TryParse(TxtBenchmarkStart.Text, out var start) ||
                !double.TryParse(TxtBenchmarkDuration.Text, out var duration))
                throw new ArgumentException("Enter start and duration in seconds.");

            var choose = new OpenFileDialog
            {
                Filter = "Frame-time CSV (*.csv)|*.csv",
                InitialDirectory = Path.Combine(_rootDir, "logs", "benchmarks"),
                Title = "Choose recording A (baseline)"
            };
            if (choose.ShowDialog(this) != true) return;
            var baseline = choose.FileName;
            choose.Title = "Choose recording B (comparison)";
            if (choose.ShowDialog(this) != true) return;
            var candidate = choose.FileName;
            if (string.Equals(baseline, candidate, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose two different recordings.");

            var button = (Button)sender;
            button.IsEnabled = false;
            try
            {
                var (a, b) = await Task.Run(() =>
                    (FrameBenchmark.Read(baseline, start, duration), FrameBenchmark.Read(candidate, start, duration)));
                TxtBenchmarkResult.Text =
                    $"A · {Path.GetFileName(baseline)}: {a.Fps:F1} FPS, p95 {a.P95Ms:F2} ms, p99 {a.P99Ms:F2} ms ({a.Frames} frames)\n" +
                    $"B · {Path.GetFileName(candidate)}: {b.Fps:F1} FPS, p95 {b.P95Ms:F2} ms, p99 {b.P99Ms:F2} ms ({b.Frames} frames)\n" +
                    $"B vs A: {(b.Fps / a.Fps - 1) * 100:+0.0;-0.0;0.0}% FPS, " +
                    $"{b.P95Ms - a.P95Ms:+0.00;-0.00;0.00} ms p95, {b.P99Ms - a.P99Ms:+0.00;-0.00;0.00} ms p99.";
            }
            finally { button.IsEnabled = true; }
        }
        catch (Exception ex)
        {
            TxtBenchmarkResult.Text = ex.Message;
        }
    }
}
