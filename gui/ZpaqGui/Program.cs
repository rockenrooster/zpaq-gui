using System.Diagnostics;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ZpaqGui;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
            return ZpaqRuntime.SelfTest(AppContext.BaseDirectory);
        if (args.Length == 1 && args[0] == "--install-context-menu")
            return ContextMenuInstaller.RunInstall();
        if (args.Length == 1 && args[0] == "--uninstall-context-menu")
            return ContextMenuInstaller.RunUninstall();

        ApplicationConfiguration.Initialize();

        var options = LaunchOptions.Parse(args);
        if (args.Length == 0)
            ContextMenuInstaller.PromptInstallIfNeeded();

        var form = new MainForm(options);
        Application.Run(form);
        return 0;
    }
}

internal sealed class LaunchOptions
{
    public string? Mode { get; private set; }
    public string? WorkingDirectory { get; private set; }
    public string? Method { get; private set; }
    public bool CloseOnSuccess { get; private set; }
    public List<string> Paths { get; } = new();

    public static LaunchOptions Parse(string[] args)
    {
        var options = new LaunchOptions();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--add-dialog":
                case "--add-here":
                case "--extract-dialog":
                case "--extract-here":
                case "--extract-to":
                case "--test":
                case "--list":
                case "--open":
                    options.Mode = args[i][2..];
                    break;
                case "--cwd" when i + 1 < args.Length:
                    options.WorkingDirectory = args[++i];
                    break;
                case "--method" when i + 1 < args.Length:
                    options.Method = args[++i];
                    break;
                case "--close-on-success":
                    options.CloseOnSuccess = true;
                    break;
                default:
                    options.Paths.Add(args[i]);
                    break;
            }
        }
        return options;
    }
}

internal sealed class MainForm : Form
{
    private readonly string _baseDir = AppContext.BaseDirectory;
    private readonly TextBox _archive = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, Width = 520 };
    private readonly ListBox _paths = new() { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _action = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _method = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
    private readonly NumericUpDown _threads = new() { Minimum = 0, Maximum = 128, Width = 70 };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Width = 160 };
    private readonly TextBox _output = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font(FontFamily.GenericMonospace, 9),
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
    };
    private readonly CheckBox _force = new() { Text = "Force", AutoSize = true };
    private readonly CheckBox _all = new() { Text = "All versions", AutoSize = true };
    private readonly Button _run = new() { Text = "Run", Width = 90 };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Minimum = 0, Maximum = 1000 };
    private readonly Label _status = new() { AutoSize = true, Text = "Idle", Padding = new Padding(0, 5, 0, 0) };
    private readonly Label _percent = new() { AutoSize = true, Text = "0%", Padding = new Padding(8, 5, 0, 0) };
    private readonly Label _speed = new() { AutoSize = true, Text = "0 MB/s", Padding = new Padding(8, 5, 0, 0) };
    private readonly Label _elapsed = new() { AutoSize = true, Text = "00:00", Padding = new Padding(8, 5, 0, 0) };
    private readonly System.Windows.Forms.Timer _metricsTimer = new() { Interval = 500 };
    private readonly Stopwatch _runClock = new();
    private double _totalMb;
    private double _doneMb;
    private bool _gotByteProgress;
    private bool _archiveChanged;
    private readonly bool _closeOnSuccess;

    public MainForm(LaunchOptions options)
    {
        _closeOnSuccess = options.CloseOnSuccess;
        Text = "ZPAQ";
        Width = 900;
        Height = 620;
        MinimumSize = new Size(720, 470);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        _action.Items.AddRange(new object[] { "Add", "Extract", "List", "Test" });
        _action.SelectedIndex = 0;
        _method.Items.AddRange(new object[] { "0", "1", "2", "3", "4", "5" });
        _method.SelectedItem = "1";

        BuildUi();
        ApplyLaunchOptions(options);
        _metricsTimer.Tick += (_, _) => UpdateMetrics();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (Tag as string is "autorun")
            await RunAsync();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        Controls.Add(root);

        var archiveRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 4, AutoSize = true };
        archiveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        archiveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        archiveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        archiveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        archiveRow.Controls.Add(new Label { Text = "Archive", AutoSize = true, Padding = new Padding(0, 6, 8, 0) }, 0, 0);
        archiveRow.Controls.Add(_archive, 1, 0);
        archiveRow.Controls.Add(Button("Browse", BrowseArchive), 2, 0);
        archiveRow.Controls.Add(Button("Open", OpenArchive), 3, 0);
        root.Controls.Add(archiveRow, 0, 0);

        var pathPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        pathPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pathPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pathPanel.Controls.Add(_paths, 0, 0);
        var pathButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        pathButtons.Controls.Add(Button("Add files", AddFiles));
        pathButtons.Controls.Add(Button("Add folder", AddFolder));
        pathButtons.Controls.Add(Button("Remove", RemoveSelected));
        pathButtons.Controls.Add(Button("Clear", () => _paths.Items.Clear()));
        pathPanel.Controls.Add(pathButtons, 0, 1);
        root.Controls.Add(pathPanel, 0, 1);

        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        options.Controls.Add(new Label { Text = "Action", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        options.Controls.Add(_action);
        options.Controls.Add(new Label { Text = "Method", AutoSize = true, Padding = new Padding(12, 7, 0, 0) });
        options.Controls.Add(_method);
        options.Controls.Add(new Label { Text = "Threads", AutoSize = true, Padding = new Padding(12, 7, 0, 0) });
        options.Controls.Add(_threads);
        options.Controls.Add(new Label { Text = "Password", AutoSize = true, Padding = new Padding(12, 7, 0, 0) });
        options.Controls.Add(_password);
        options.Controls.Add(_force);
        options.Controls.Add(_all);
        options.Controls.Add(_run);
        options.Controls.Add(Button("Install menu", InstallContextMenu));
        options.Controls.Add(Button("Remove menu", RemoveContextMenu));
        _run.Click += async (_, _) => await RunAsync();
        root.Controls.Add(options, 0, 2);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, Padding = new Padding(0, 4, 0, 4) };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metrics.Controls.Add(_progress, 0, 0);
        metrics.Controls.Add(_percent, 1, 0);
        metrics.Controls.Add(_speed, 2, 0);
        metrics.Controls.Add(_elapsed, 3, 0);
        metrics.Controls.Add(_status, 4, 0);
        root.Controls.Add(metrics, 0, 3);

        root.Controls.Add(_output, 0, 4);
    }

    private void ApplyLaunchOptions(LaunchOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
            Environment.CurrentDirectory = options.WorkingDirectory;
        if (options.Method is "0" or "1" or "2" or "3" or "4" or "5")
            _method.SelectedItem = options.Method;

        var archiveMode = options.Mode is "extract-dialog" or "extract-here" or "extract-to" or "test" or "list" or "open";
        if (archiveMode)
        {
            _archive.Text = options.Paths.FirstOrDefault(IsArchive) ?? options.Paths.FirstOrDefault() ?? _archive.Text;
        }
        else
        {
            foreach (var path in options.Paths.Where(p => !string.IsNullOrWhiteSpace(p)))
                _paths.Items.Add(path);
        }

        switch (options.Mode)
        {
            case "add-dialog":
                _action.SelectedItem = "Add";
                SuggestArchive();
                break;
            case "add-here":
                _action.SelectedItem = "Add";
                SuggestArchive();
                Tag = "autorun";
                break;
            case "extract-dialog":
                _action.SelectedItem = "Extract";
                _force.Checked = true;
                AddExtractTarget(ExistingDirectory(Path.GetDirectoryName(_archive.Text)));
                break;
            case "open":
                _action.SelectedItem = "List";
                Tag = "autorun";
                break;
            case "extract-here":
                _action.SelectedItem = "Extract";
                _force.Checked = true;
                AddExtractTarget(ExistingDirectory(Path.GetDirectoryName(_archive.Text)));
                Tag = "autorun";
                break;
            case "extract-to":
                _action.SelectedItem = "Extract";
                _force.Checked = true;
                if (!string.IsNullOrWhiteSpace(_archive.Text))
                    AddExtractTarget(DefaultExtractFolder(_archive.Text));
                Tag = "autorun";
                break;
            case "test":
                _action.SelectedItem = "Test";
                Tag = "autorun";
                break;
            case "list":
                _action.SelectedItem = "List";
                Tag = "autorun";
                break;
            default:
                if (string.IsNullOrWhiteSpace(_archive.Text))
                    _archive.Text = Path.Combine(Environment.CurrentDirectory, "archive.zpaq");
                break;
        }
    }

    private static Button Button(string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true, Margin = new Padding(4) };
        button.Click += (_, _) => click();
        return button;
    }

    private void BrowseArchive()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "ZPAQ archives (*.zpaq)|*.zpaq|All files (*.*)|*.*",
            FileName = string.IsNullOrWhiteSpace(_archive.Text) ? "archive.zpaq" : Path.GetFileName(_archive.Text),
            InitialDirectory = ExistingDirectory(Path.GetDirectoryName(_archive.Text))
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _archive.Text = dialog.FileName;
    }

    private void OpenArchive()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "ZPAQ archives (*.zpaq)|*.zpaq|All files (*.*)|*.*",
            InitialDirectory = ExistingDirectory(Path.GetDirectoryName(_archive.Text))
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _archive.Text = dialog.FileName;
            _action.SelectedItem = "List";
        }
    }

    private void AddFiles()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Filter = "All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            foreach (var file in dialog.FileNames)
                _paths.Items.Add(file);
        SuggestArchive();
    }

    private void AddFolder()
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _paths.Items.Add(dialog.SelectedPath);
        SuggestArchive();
    }

    private void RemoveSelected()
    {
        var selected = _paths.SelectedItems.Cast<object>().ToArray();
        foreach (var item in selected)
            _paths.Items.Remove(item);
    }

    private void InstallContextMenu()
    {
        try
        {
            ContextMenuInstaller.InstallCurrent();
            MessageBox.Show(this, "Right-click menu entries installed.", "ZPAQ", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not install the context menu:\n\n{ex.Message}", "ZPAQ", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RemoveContextMenu()
    {
        if (MessageBox.Show(this, "Remove ZPAQ right-click menu entries?", "ZPAQ", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            ContextMenuInstaller.Uninstall();
            MessageBox.Show(this, "Right-click menu entries removed.", "ZPAQ", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not remove the context menu:\n\n{ex.Message}", "ZPAQ", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RunAsync()
    {
        var zpaq = ZpaqRuntime.GetExecutablePath(_baseDir);
        if (!File.Exists(zpaq))
        {
            MessageBox.Show(this, $"Missing {zpaq}", "ZPAQ", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _run.Enabled = false;
        _output.Clear();
        ResetMetrics();
        var succeeded = false;
        try
        {
            foreach (var command in BuildCommands())
                await RunProcessAsync(zpaq, command);
            succeeded = true;
        }
        catch (Exception ex)
        {
            AppendLine(ex.Message);
        }
        finally
        {
            _metricsTimer.Stop();
            UpdateMetrics();
            _run.Enabled = true;
        }

        if (succeeded && _closeOnSuccess && (_action.SelectedItem?.ToString() != "Add" || _archiveChanged))
            Close();
    }

    private IEnumerable<ZpaqCommand> BuildCommands()
    {
        var archive = _archive.Text.Trim();
        if (string.IsNullOrWhiteSpace(archive))
            throw new InvalidOperationException("Choose an archive.");

        var selectedPaths = _paths.Items.Cast<string>().Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        var args = new List<string>();
        var cwd = ExistingDirectory(Path.GetDirectoryName(archive));

        switch (_action.SelectedItem?.ToString())
        {
            case "Add":
                if (selectedPaths.Length == 0) throw new InvalidOperationException("Add at least one file or folder.");
                cwd = CommonParent(selectedPaths) ?? cwd;
                args.AddRange(new[] { "add", archive });
                args.AddRange(selectedPaths.Select(path => ArchivePath(path, cwd)));
                args.Add("-method");
                args.Add(_method.Text);
                break;
            case "Extract":
                args.AddRange(new[] { "extract", archive });
                if (_all.Checked) args.Add("-all");
                var target = selectedPaths.FirstOrDefault() ?? cwd;
                Directory.CreateDirectory(target);
                args.Add("-to");
                args.Add(target);
                break;
            case "List":
                args.AddRange(new[] { "list", archive });
                if (_all.Checked) args.Add("-all");
                break;
            case "Test":
                args.AddRange(new[] { "extract", archive, "-test" });
                break;
            default:
                throw new InvalidOperationException("Choose an action.");
        }

        if (_force.Checked) args.Add("-force");
        if (_threads.Value > 0)
        {
            args.Add("-threads");
            args.Add(((int)_threads.Value).ToString());
        }
        if (!string.IsNullOrEmpty(_password.Text))
        {
            args.Add("-key");
            args.Add(_password.Text);
        }

        yield return new ZpaqCommand(cwd, args);
    }

    private async Task RunProcessAsync(string zpaq, ZpaqCommand command)
    {
        AppendLine($"> {Quote(zpaq)} {string.Join(" ", command.Args.Select(Quote))}");
        _status.Text = "Running";
        _runClock.Restart();
        _metricsTimer.Start();

        var psi = new ProcessStartInfo(zpaq)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = command.WorkingDirectory
        };
        psi.Environment["ZPAQ_GUI_PROGRESS"] = "1";
        foreach (var arg in command.Args)
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) AppendProcessLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) AppendProcessLine(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();
        process.WaitForExit();
        _status.Text = process.ExitCode == 0 ? "Done" : "Failed";
        if (process.ExitCode == 0 && _totalMb > 0)
        {
            _doneMb = _totalMb;
            _progress.Value = _progress.Maximum;
        }
        AppendLine($"Exit code: {process.ExitCode}");
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Command failed with exit code {process.ExitCode}.");
    }

    private void SuggestArchive()
    {
        if (!string.IsNullOrWhiteSpace(_archive.Text) || _paths.Items.Count == 0)
            return;

        var first = _paths.Items[0]?.ToString();
        if (string.IsNullOrWhiteSpace(first))
            return;

        var dir = Directory.Exists(first) ? Directory.GetParent(first)?.FullName : Path.GetDirectoryName(first);
        dir ??= Environment.CurrentDirectory;
        var name = Path.GetFileName(first.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = "archive";
        _archive.Text = Path.Combine(dir, name + ".zpaq");
    }

    private static bool IsArchive(string path) =>
        string.Equals(Path.GetExtension(path), ".zpaq", StringComparison.OrdinalIgnoreCase);

    private static string DefaultExtractFolder(string archive)
    {
        var dir = Path.GetDirectoryName(archive) ?? Environment.CurrentDirectory;
        var name = Path.GetFileNameWithoutExtension(archive);
        return Path.Combine(dir, name);
    }

    private static string ExistingDirectory(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Directory.Exists(path) ? path : Environment.CurrentDirectory;

    private static string Quote(string value) =>
        value.Any(char.IsWhiteSpace) ? "\"" + value.Replace("\"", "\\\"") + "\"" : value;

    private void AppendLine(string text)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(AppendLine), text);
            return;
        }
        _output.AppendText(text + Environment.NewLine);
    }

    private void AppendProcessLine(string text)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(AppendProcessLine), text);
            return;
        }

        if (ParseMetrics(text))
            return;
        AppendLine(text);
    }

    private void ResetMetrics()
    {
        _runClock.Reset();
        _totalMb = 0;
        _doneMb = 0;
        _gotByteProgress = false;
        _archiveChanged = false;
        _progress.Value = 0;
        _status.Text = "Queued";
        _percent.Text = "0%";
        _speed.Text = "0 MB/s";
        _elapsed.Text = "00:00";
    }

    private void UpdateMetrics()
    {
        var elapsed = _runClock.Elapsed;
        _elapsed.Text = elapsed.TotalHours >= 1 ? elapsed.ToString(@"hh\:mm\:ss") : elapsed.ToString(@"mm\:ss");

        if (_totalMb > 0)
        {
            var ratio = Math.Clamp(_doneMb / _totalMb, 0, 1);
            _progress.Value = Math.Min(_progress.Maximum, (int)Math.Round(ratio * _progress.Maximum));
            _percent.Text = $"{ratio * 100:0.0}%";
        }

        _speed.Text = elapsed.TotalSeconds > 0 && _doneMb > 0
            ? $"{_doneMb / elapsed.TotalSeconds:0.0} MB/s"
            : "0 MB/s";
    }

    private bool ParseMetrics(string text)
    {
        var guiProgress = Regex.Match(text, @"^ZPAQ_PROGRESS\s+(\S+)\s+([0-9.]+)\s+([0-9.]+)");
        if (guiProgress.Success
            && double.TryParse(guiProgress.Groups[2].Value, out var doneBytes)
            && double.TryParse(guiProgress.Groups[3].Value, out var totalBytes))
        {
            _gotByteProgress = true;
            _doneMb = doneBytes / 1_000_000.0;
            _totalMb = Math.Max(_totalMb, totalBytes / 1_000_000.0);
            _status.Text = guiProgress.Groups[1].Value.Equals("extract", StringComparison.OrdinalIgnoreCase)
                ? "Extracting"
                : "Adding";
            UpdateMetrics();
            return true;
        }

        var adding = Regex.Match(text, @"Adding\s+([0-9.]+)\s+MB", RegexOptions.IgnoreCase);
        if (adding.Success && double.TryParse(adding.Groups[1].Value, out var addTotal))
        {
            _totalMb = Math.Max(_totalMb, addTotal);
            _status.Text = "Adding";
            UpdateMetrics();
            return false;
        }

        var extracting = Regex.Match(text, @"Extracting\s+([0-9.]+)\s+MB", RegexOptions.IgnoreCase);
        if (extracting.Success && double.TryParse(extracting.Groups[1].Value, out var extractTotal))
        {
            _totalMb = Math.Max(_totalMb, extractTotal);
            _status.Text = "Extracting";
            UpdateMetrics();
            return false;
        }

        var block = Regex.Match(text, @"\[[^\]]+\]\s*->\s*([0-9]+)|\[[^\]]+\]\s*([0-9]+)\s+-method");
        if (!_gotByteProgress && block.Success)
        {
            var bytesText = block.Groups[1].Success ? block.Groups[1].Value : block.Groups[2].Value;
            if (double.TryParse(bytesText, out var bytes))
            {
                _doneMb += bytes / 1_000_000.0;
                UpdateMetrics();
            }
        }

        if (text.Contains("all OK", StringComparison.OrdinalIgnoreCase))
            _status.Text = "Done";

        var changed = Regex.Match(text, @"([0-9]+)\s+\+added,\s+([0-9]+)\s+-removed\.");
        if (changed.Success
            && int.TryParse(changed.Groups[1].Value, out var added)
            && int.TryParse(changed.Groups[2].Value, out var removed)
            && added + removed > 0)
        {
            _archiveChanged = true;
        }
        return false;
    }

    private void AddExtractTarget(string target)
    {
        if (!string.IsNullOrWhiteSpace(target) && _paths.Items.Count == 0)
            _paths.Items.Add(target);
    }

    private static string ArchivePath(string path, string cwd)
    {
        try
        {
            var relative = Path.GetRelativePath(cwd, path);
            if (!relative.StartsWith("..") && !Path.IsPathRooted(relative))
                return relative;
        }
        catch
        {
        }
        return path;
    }

    private static string? CommonParent(IEnumerable<string> paths)
    {
        var parents = paths
            .Select(PathParent)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path!).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            .ToArray();
        if (parents.Length == 0)
            return null;

        var common = parents[0];
        foreach (var parent in parents.Skip(1))
        {
            while (!parent.Equals(common, StringComparison.OrdinalIgnoreCase)
                   && !parent.StartsWith(common + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                   && !parent.StartsWith(common + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var next = Directory.GetParent(common)?.FullName;
                if (string.IsNullOrWhiteSpace(next))
                    return null;
                common = next.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }
        return common;
    }

    private static string? PathParent(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Directory.Exists(trimmed)
            ? Directory.GetParent(trimmed)?.FullName
            : Path.GetDirectoryName(trimmed);
    }

    private sealed record ZpaqCommand(string WorkingDirectory, List<string> Args);
}

internal static class ZpaqRuntime
{
    public static string GetExecutablePath(string baseDir)
    {
        var local = Path.Combine(baseDir, "zpaq64.exe");
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("zpaq64.exe");
        if (stream is null)
            return local;

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZpaqGui");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"zpaq64-{hash}.exe");
        if (!File.Exists(path))
            File.WriteAllBytes(path, bytes);
        return path;
    }

    public static int SelfTest(string baseDir)
    {
        var zpaq = GetExecutablePath(baseDir);
        var process = Process.Start(new ProcessStartInfo(zpaq)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        process?.WaitForExit();
        return File.Exists(zpaq) ? 0 : 1;
    }
}

internal static class ContextMenuInstaller
{
    private const string CommandStore = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell";
    private const string SettingsPath = @"Software\ZpaqGui";
    private const string SuppressInstallPromptValue = "SuppressContextMenuPrompt";

    private static readonly (string Id, string Label, string Arguments)[] Commands =
    {
        ("ZPAQ.addDialog", "Add to archive...", "--add-dialog \"%1\""),
        ("ZPAQ.addHere", "Add to .zpaq", "--add-here \"%1\""),
        ("ZPAQ.addM1", "Add to .zpaq -m1", "--add-here --close-on-success --method 1 \"%1\""),
        ("ZPAQ.addM2", "Add to .zpaq -m2", "--add-here --close-on-success --method 2 \"%1\""),
        ("ZPAQ.addM3", "Add to .zpaq -m3", "--add-here --close-on-success --method 3 \"%1\""),
        ("ZPAQ.addM4", "Add to .zpaq -m4", "--add-here --close-on-success --method 4 \"%1\""),
        ("ZPAQ.addM5", "Add to .zpaq -m5", "--add-here --close-on-success --method 5 \"%1\""),
        ("ZPAQ.openHere", "Open ZPAQ here", "--cwd \"%V\""),
        ("ZPAQ.open", "Open archive", "--open \"%1\""),
        ("ZPAQ.extractDialog", "Extract files...", "--extract-dialog \"%1\""),
        ("ZPAQ.extractHere", "Extract here", "--extract-here --close-on-success \"%1\""),
        ("ZPAQ.extractTo", "Extract to folder", "--extract-to --close-on-success \"%1\""),
        ("ZPAQ.test", "Test archive", "--test \"%1\""),
        ("ZPAQ.list", "List archive", "--list \"%1\"")
    };

    private static readonly (string Path, string[] Commands)[] Menus =
    {
        (@"Software\Classes\*\shell\ZPAQ", new[]
        {
            "ZPAQ.addDialog",
            "ZPAQ.addHere",
            "ZPAQ.addM1",
            "ZPAQ.addM2",
            "ZPAQ.addM3",
            "ZPAQ.addM4",
            "ZPAQ.addM5"
        }),
        (@"Software\Classes\Directory\shell\ZPAQ", new[]
        {
            "ZPAQ.addDialog",
            "ZPAQ.addHere",
            "ZPAQ.addM1",
            "ZPAQ.addM2",
            "ZPAQ.addM3",
            "ZPAQ.addM4",
            "ZPAQ.addM5"
        }),
        (@"Software\Classes\Directory\Background\shell\ZPAQ", new[] { "ZPAQ.openHere" }),
        (@"Software\Classes\SystemFileAssociations\.zpaq\shell\ZPAQ", new[]
        {
            "ZPAQ.open",
            "ZPAQ.extractDialog",
            "ZPAQ.extractHere",
            "ZPAQ.extractTo",
            "ZPAQ.test",
            "ZPAQ.list"
        })
    };

    public static void PromptInstallIfNeeded()
    {
        var exePath = CurrentExePath();
        if (IsInstalledFor(exePath))
            return;
        if (IsInstallPromptSuppressed())
            return;

        var answer = MessageBox.Show(
            "Install ZPAQ right-click menu entries for this Windows user?",
            "ZPAQ",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            SetInstallPromptSuppressed(true);
            return;
        }

        try
        {
            Install(exePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not install the context menu:\n\n{ex.Message}",
                "ZPAQ",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    public static void InstallCurrent() =>
        Install(CurrentExePath());

    public static int RunInstall()
    {
        try
        {
            InstallCurrent();
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    public static int RunUninstall()
    {
        try
        {
            Uninstall();
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static bool IsInstalledFor(string exePath)
    {
        var expectedAdd = Command(exePath, "--add-here --close-on-success --method 1 \"%1\"");
        var actualAdd = Registry.GetValue(
            $@"HKEY_CURRENT_USER\{DirectCommandPath(Menus[0].Path, 2, "ZPAQ.addM1")}\command",
            "",
            null) as string;
        var expectedExtract = Command(exePath, "--extract-here --close-on-success \"%1\"");
        var actualExtract = Registry.GetValue(
            $@"HKEY_CURRENT_USER\{DirectCommandPath(Menus[3].Path, 2, "ZPAQ.extractHere")}\command",
            "",
            null) as string;
        return string.Equals(expectedAdd, actualAdd, StringComparison.OrdinalIgnoreCase)
            && string.Equals(expectedExtract, actualExtract, StringComparison.OrdinalIgnoreCase);
    }

    private static void Install(string exePath)
    {
        Uninstall();

        foreach (var (path, commandIds) in Menus)
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key?.SetValue("MUIVerb", "ZPAQ");
            key?.SetValue("Icon", exePath);
            key?.SetValue("SubCommands", "");

            for (var i = 0; i < commandIds.Length; i++)
            {
                var commandDef = Commands.First(c => c.Id == commandIds[i]);
                var commandPath = DirectCommandPath(path, i, commandDef.Id);

                using var item = Registry.CurrentUser.CreateSubKey(commandPath);
                item?.SetValue("MUIVerb", commandDef.Label);
                item?.SetValue("Icon", exePath);

                using var command = Registry.CurrentUser.CreateSubKey($@"{commandPath}\command");
                command?.SetValue("", Command(exePath, commandDef.Arguments));
            }
        }
        SetInstallPromptSuppressed(false);
        RefreshExplorer();
    }

    public static void Uninstall()
    {
        foreach (var (path, _) in Menus)
            Registry.CurrentUser.DeleteSubKeyTree(path, false);

        foreach (var (name, _, _) in Commands)
            Registry.CurrentUser.DeleteSubKeyTree($@"{CommandStore}\{name}", false);
        SetInstallPromptSuppressed(true);
        RefreshExplorer();
    }

    private static bool IsInstallPromptSuppressed() =>
        Registry.GetValue($@"HKEY_CURRENT_USER\{SettingsPath}", SuppressInstallPromptValue, 0) is int value && value != 0;

    private static void SetInstallPromptSuppressed(bool suppressed)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsPath);
        key?.SetValue(SuppressInstallPromptValue, suppressed ? 1 : 0, RegistryValueKind.DWord);
    }

    private static string Command(string exePath, string arguments) =>
        $"\"{exePath}\" {arguments}";

    private static string DirectCommandPath(string menuPath, int index, string commandId) =>
        $@"{menuPath}\shell\{index + 1:00}_{commandId.Replace('.', '_')}";

    private static string CurrentExePath() =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? Application.ExecutablePath;

    private static void RefreshExplorer() =>
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
