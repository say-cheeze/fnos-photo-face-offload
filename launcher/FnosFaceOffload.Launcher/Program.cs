using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace FnosFaceOffload.Launcher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly string root;
        private readonly string settingsPath;

        private readonly TextBox pythonPath = new TextBox();
        private readonly TextBox photoIndexPath = new TextBox();
        private readonly TextBox modelDirPath = new TextBox();
        private readonly NumericUpDown detThreshold = new NumericUpDown();
        private readonly NumericUpDown onlineThreshold = new NumericUpDown();
        private readonly Label stageValue = new Label();
        private readonly Label progressValue = new Label();
        private readonly Label facesValue = new Label();
        private readonly Label elapsedValue = new Label();
        private readonly Label outputValue = new Label();
        private readonly TextBox logBox = new TextBox();
        private readonly Timer timer = new Timer();

        public MainForm()
        {
            root = FindProjectRoot();
            settingsPath = Path.Combine(root, "config.local.json");

            Text = "飞牛相册人脸识别离线计算工具";
            Width = 980;
            Height = 720;
            MinimumSize = new Size(860, 560);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildRunPage());
            tabs.TabPages.Add(BuildSettingsPage());
            Controls.Add(tabs);

            timer.Interval = 5000;
            timer.Tick += delegate { RefreshStatus(); };

            LoadSettings();
            RefreshStatus();
            timer.Start();
        }

        private TabPage BuildRunPage()
        {
            var page = new TabPage("运行");
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(12)
            };
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            buttons.Controls.Add(MakeButton("安装/更新依赖", InstallDependencies));
            buttons.Controls.Add(MakeButton("选择照片索引", PickPhotoIndex));
            buttons.Controls.Add(MakeButton("选择模型目录", PickModelFolder));
            buttons.Controls.Add(MakeButton("开始全量识别", StartDetection));
            buttons.Controls.Add(MakeButton("生成预览图", MakePreviewSheets));
            buttons.Controls.Add(MakeButton("打开最新预览", OpenLatestPreview));
            buttons.Controls.Add(MakeButton("打开结果目录", OpenOutputs));
            buttons.Controls.Add(MakeButton("刷新状态", RefreshStatus));
            buttons.Controls.Add(MakeButton("打开项目目录", OpenRoot));
            panel.Controls.Add(buttons);

            var status = new TableLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Top,
                ColumnCount = 2,
                Padding = new Padding(0, 10, 0, 8)
            };
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddStatusRow(status, "当前阶段", stageValue);
            AddStatusRow(status, "进度", progressValue);
            AddStatusRow(status, "人脸数量", facesValue);
            AddStatusRow(status, "耗时", elapsedValue);
            AddStatusRow(status, "输出目录", outputValue);
            panel.Controls.Add(status);

            panel.Controls.Add(new Label
            {
                AutoSize = true,
                ForeColor = Color.DarkRed,
                Text = "提示：写回 NAS 数据库前，请先查看预览图，并备份 NAS 相册数据库。",
                Padding = new Padding(0, 2, 0, 8)
            });

            logBox.Multiline = true;
            logBox.ScrollBars = ScrollBars.Both;
            logBox.WordWrap = false;
            logBox.ReadOnly = true;
            logBox.Dock = DockStyle.Fill;
            logBox.Font = new Font("Consolas", 9F);
            panel.Controls.Add(logBox);

            page.Controls.Add(panel);
            return page;
        }

        private TabPage BuildSettingsPage()
        {
            var page = new TabPage("设置");
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(12)
            };

            var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            AddRow(grid, "Python 路径", pythonPath, @"C:\Path\To\python.exe");
            AddRow(grid, "照片索引", photoIndexPath, @"data\fnos_photos_all.jsonl");
            AddRow(grid, "模型目录", modelDirPath, @"models\models\face-model-1.0.1");

            detThreshold.DecimalPlaces = 2;
            detThreshold.Increment = 0.05M;
            detThreshold.Minimum = 0.05M;
            detThreshold.Maximum = 0.95M;
            detThreshold.Value = 0.45M;
            AddRow(grid, "检测阈值", detThreshold);

            onlineThreshold.DecimalPlaces = 2;
            onlineThreshold.Increment = 0.01M;
            onlineThreshold.Minimum = 0.30M;
            onlineThreshold.Maximum = 0.95M;
            onlineThreshold.Value = 0.64M;
            AddRow(grid, "聚类阈值", onlineThreshold);
            panel.Controls.Add(grid);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 12, 0, 0) };
            buttons.Controls.Add(MakeButton("保存设置", SaveSettings));
            buttons.Controls.Add(MakeButton("选择 Python", PickPython));
            buttons.Controls.Add(MakeButton("选择照片索引", PickPhotoIndex));
            buttons.Controls.Add(MakeButton("选择模型目录", PickModelFolder));
            buttons.Controls.Add(MakeButton("打开 Python 下载页", OpenPythonDownload));
            buttons.Controls.Add(MakeButton("检查环境", CheckEnvironment));
            panel.Controls.Add(buttons);

            page.Controls.Add(panel);
            return page;
        }

        private Button MakeButton(string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(4), Padding = new Padding(8, 4, 8, 4) };
            button.Click += delegate
            {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            return button;
        }

        private void AddStatusRow(TableLayoutPanel grid, string label, Label value)
        {
            value.AutoSize = true;
            value.MaximumSize = new Size(760, 0);
            value.Text = "-";
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 4, 0, 4) });
            grid.Controls.Add(value);
        }

        private void AddRow(TableLayoutPanel grid, string label, Control control, string placeholder)
        {
            control.Dock = DockStyle.Fill;
            var textBox = control as TextBox;
            if (textBox != null && !string.IsNullOrEmpty(placeholder)) textBox.PlaceholderText = placeholder;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 6) });
            grid.Controls.Add(control);
        }

        private void AddRow(TableLayoutPanel grid, string label, Control control)
        {
            AddRow(grid, label, control, "");
        }

        private void StartDetection()
        {
            SaveSettings();
            var errors = CheckPrerequisites().ToArray();
            if (errors.Length > 0)
            {
                MessageBox.Show("还不能开始：\r\n\r\n" + string.Join("\r\n", errors), "缺少运行环境", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var scriptPath = CreatePowerShellScript("start_full", new[]
            {
                "$ErrorActionPreference = 'Stop'",
                "$py = " + PsSingleQuote(ResolvePython()),
                "if (!(Test-Path .\\.venv\\Scripts\\python.exe)) { & $py -m venv .venv }",
                ".\\.venv\\Scripts\\python.exe -m ensurepip --upgrade",
                ".\\.venv\\Scripts\\python.exe -m pip install -U pip",
                ".\\.venv\\Scripts\\python.exe -m pip install -r requirements.txt",
                ".\\.venv\\Scripts\\python.exe -m pip uninstall -y onnxruntime",
                ".\\.venv\\Scripts\\python.exe -m pip install --force-reinstall onnxruntime-directml",
                "& .\\scripts\\run_official_faces_full.ps1 -DetThresh " + DecimalText(detThreshold.Value) + " -OnlineThresh " + DecimalText(onlineThreshold.Value)
            });
            StartPowerShell(scriptPath);
            Append("识别任务已在后台启动。");
        }

        private void InstallDependencies()
        {
            SaveSettings();
            var py = ResolvePython();
            if (!File.Exists(py))
            {
                MessageBox.Show("请先选择有效的 python.exe。", "缺少 Python", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var scriptPath = CreatePowerShellScript("install_deps", new[]
            {
                "$ErrorActionPreference = 'Stop'",
                "$py = " + PsSingleQuote(py),
                "if (!(Test-Path .\\.venv\\Scripts\\python.exe)) { & $py -m venv .venv }",
                ".\\.venv\\Scripts\\python.exe -m ensurepip --upgrade",
                ".\\.venv\\Scripts\\python.exe -m pip install -U pip",
                ".\\.venv\\Scripts\\python.exe -m pip install -r requirements.txt",
                ".\\.venv\\Scripts\\python.exe -m pip uninstall -y onnxruntime",
                ".\\.venv\\Scripts\\python.exe -m pip install --force-reinstall onnxruntime-directml",
                "Write-Host 'Dependencies installed.'"
            });
            StartPowerShell(scriptPath);
            Append("依赖安装任务已在后台启动。");
        }

        private void MakePreviewSheets()
        {
            var results = FindLatestResultsJson();
            if (results == null)
            {
                MessageBox.Show("没有找到 results.json，请先运行识别。", "缺少识别结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var python = Path.Combine(root, ".venv", "Scripts", "python.exe");
            if (!File.Exists(python))
            {
                MessageBox.Show("请先安装依赖。", "缺少 Python 环境", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var outDir = Path.Combine(Path.GetDirectoryName(results), "cluster_sheets_top");
            var scriptPath = CreatePowerShellScript("make_preview", new[]
            {
                "$ErrorActionPreference = 'Stop'",
                ".\\.venv\\Scripts\\python.exe .\\scripts\\make_cluster_sheets.py --results " + PsSingleQuote(results) + " --out-dir " + PsSingleQuote(outDir) + " --top 120 --per-cluster 30 --rank-by-filtered --min-score 0.65 --min-short 80",
                "Write-Host 'Preview sheets written to:' " + PsSingleQuote(outDir)
            });
            StartPowerShell(scriptPath);
            Append("预览图生成任务已在后台启动。");
        }

        private void OpenLatestPreview()
        {
            var outputs = Path.Combine(root, "outputs");
            if (!Directory.Exists(outputs))
            {
                MessageBox.Show("还没有结果目录。", "没有预览", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var preview = Directory.GetDirectories(outputs, "cluster_sheets*", SearchOption.AllDirectories)
                .Select(p => new DirectoryInfo(p))
                .OrderByDescending(d => d.LastWriteTimeUtc)
                .FirstOrDefault();
            if (preview == null)
            {
                MessageBox.Show("没有找到预览目录，请先点击“生成预览图”。", "没有预览", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            OpenFolder(preview.FullName);
        }

        private void RefreshStatus()
        {
            var logs = Path.Combine(root, "logs");
            if (!Directory.Exists(logs))
            {
                SetStatus("-", "-", "-", "-", "-");
                logBox.Text = "暂无日志。";
                return;
            }

            var latest = Directory.GetFiles(logs, "status_*.json")
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (latest == null)
            {
                SetStatus("-", "-", "-", "-", "-");
                logBox.Text = "暂无 status_*.json 状态文件。";
                return;
            }

            var raw = File.ReadAllText(latest.FullName, Encoding.UTF8);
            logBox.Text = "状态文件：" + latest.FullName + Environment.NewLine + Environment.NewLine + raw;
            UpdateStatusSummary(raw);
        }

        private void UpdateStatusSummary(string rawJson)
        {
            try
            {
                using (var doc = JsonDocument.Parse(rawJson))
                {
                    var element = doc.RootElement;
                    var stage = GetString(element, "stage", "-");
                    var processed = GetString(element, "processed", "");
                    var total = GetString(element, "total", GetString(element, "photoCount", ""));
                    var progress = string.IsNullOrEmpty(processed) ? total : processed + " / " + total;
                    var faces = GetString(element, "faces", "-");
                    var elapsed = GetString(element, "elapsedSec", "-");
                    if (decimal.TryParse(elapsed, NumberStyles.Any, CultureInfo.InvariantCulture, out var sec)) elapsed = FormatSeconds(sec);
                    SetStatus(stage, progress, faces, elapsed, GetString(element, "outDir", "-"));
                }
            }
            catch
            {
                SetStatus("状态解析失败", "-", "-", "-", "-");
            }
        }

        private void SetStatus(string stage, string progress, string faces, string elapsed, string output)
        {
            stageValue.Text = stage;
            progressValue.Text = progress;
            facesValue.Text = faces;
            elapsedValue.Text = elapsed;
            outputValue.Text = output;
        }

        private void OpenOutputs()
        {
            var path = Path.Combine(root, "outputs");
            Directory.CreateDirectory(path);
            OpenFolder(path);
        }

        private void OpenRoot()
        {
            OpenFolder(root);
        }

        private void PickPython()
        {
            using (var dialog = new OpenFileDialog { Filter = "python.exe|python.exe|可执行文件|*.exe|所有文件|*.*" })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    pythonPath.Text = dialog.FileName;
                    SaveSettings();
                }
            }
        }

        private void OpenPythonDownload()
        {
            Process.Start(new ProcessStartInfo("https://www.python.org/downloads/windows/") { UseShellExecute = true });
        }

        private void PickPhotoIndex()
        {
            using (var dialog = new OpenFileDialog { Filter = "JSONL 照片索引|*.jsonl|JSON 文件|*.json|所有文件|*.*" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var targetDir = Path.Combine(root, "data");
                Directory.CreateDirectory(targetDir);
                var target = Path.Combine(targetDir, "fnos_photos_all.jsonl");
                File.Copy(dialog.FileName, target, true);
                photoIndexPath.Text = target;
                SaveSettings();
                Append("照片索引已复制到 " + target);
            }
        }

        private void PickModelFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "请选择包含 det.onnx 和 rec.onnx 的模型目录" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var det = Path.Combine(dialog.SelectedPath, "det.onnx");
                var rec = Path.Combine(dialog.SelectedPath, "rec.onnx");
                if (!File.Exists(det) || !File.Exists(rec))
                {
                    MessageBox.Show("选择的目录必须包含 det.onnx 和 rec.onnx。", "缺少模型文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var target = Path.Combine(root, "models", "models", "face-model-1.0.1");
                Directory.CreateDirectory(target);
                foreach (var name in new[] { "det.onnx", "rec.onnx", "genderage.onnx" })
                {
                    var source = Path.Combine(dialog.SelectedPath, name);
                    if (File.Exists(source)) File.Copy(source, Path.Combine(target, name), true);
                }
                modelDirPath.Text = target;
                SaveSettings();
                Append("模型文件已复制到 " + target);
            }
        }

        private void CheckEnvironment()
        {
            var errors = CheckPrerequisites().ToArray();
            MessageBox.Show(errors.Length == 0 ? "环境检查通过，可以开始。" : string.Join("\r\n", errors), "环境检查");
        }

        private string[] CheckPrerequisites()
        {
            return new[]
            {
                !File.Exists(Path.Combine(root, "data", "fnos_photos_all.jsonl")) ? "缺少 data/fnos_photos_all.jsonl，请点击“选择照片索引”。" : null,
                !File.Exists(Path.Combine(root, "models", "models", "face-model-1.0.1", "det.onnx")) ? "缺少 models/models/face-model-1.0.1/det.onnx，请点击“选择模型目录”。" : null,
                !File.Exists(Path.Combine(root, "models", "models", "face-model-1.0.1", "rec.onnx")) ? "缺少 models/models/face-model-1.0.1/rec.onnx，请点击“选择模型目录”。" : null,
                !File.Exists(Path.Combine(root, ".venv", "Scripts", "python.exe")) && !File.Exists(ResolvePython()) ? "缺少 Python，请在设置里选择 python.exe，或先安装 Python。" : null
            }.Where(x => x != null).ToArray();
        }

        private string ResolvePython()
        {
            var configured = pythonPath.Text.Trim();
            if (!string.IsNullOrEmpty(configured) && File.Exists(configured)) return configured;
            var bundled = Path.Combine(root, ".venv", "Scripts", "python.exe");
            if (File.Exists(bundled)) return bundled;
            var discovered = FindPythonExe();
            if (!string.IsNullOrEmpty(discovered))
            {
                pythonPath.Text = discovered;
                return discovered;
            }
            return "python";
        }

        private static string FindPythonExe()
        {
            var fromLauncher = TryRunAndRead("py", "-0p");
            if (!string.IsNullOrWhiteSpace(fromLauncher))
            {
                foreach (var line in fromLauncher.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var driveMarker = line.IndexOf(@":\", StringComparison.Ordinal);
                    var candidate = driveMarker > 0 ? line.Substring(driveMarker - 1).Trim() : line.Trim();
                    if (candidate.EndsWith("python.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) return candidate;
                }
            }

            var fromWhere = TryRunAndRead("where.exe", "python");
            if (!string.IsNullOrWhiteSpace(fromWhere))
            {
                foreach (var line in fromWhere.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var candidate = line.Trim();
                    if (candidate.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (candidate.EndsWith("python.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) return candidate;
                }
            }

            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var programs = Path.Combine(local, "Programs", "Python");
            if (Directory.Exists(programs))
            {
                var found = Directory.GetFiles(programs, "python.exe", SearchOption.AllDirectories)
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (found != null) return found.FullName;
            }
            return "";
        }

        private static string TryRunAndRead(string fileName, string arguments)
        {
            try
            {
                var process = Process.Start(new ProcessStartInfo(fileName, arguments)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                });
                if (process == null) return "";
                var output = process.StandardOutput.ReadToEnd();
                output += process.StandardError.ReadToEnd();
                process.WaitForExit(3000);
                return output;
            }
            catch
            {
                return "";
            }
        }

        private void LoadSettings()
        {
            photoIndexPath.Text = Path.Combine(root, "data", "fnos_photos_all.jsonl");
            modelDirPath.Text = Path.Combine(root, "models", "models", "face-model-1.0.1");
            try
            {
                if (!File.Exists(settingsPath)) return;
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath, Encoding.UTF8));
                if (settings == null) return;
                pythonPath.Text = settings.PythonPath ?? "";
                photoIndexPath.Text = settings.PhotoIndexPath ?? Path.Combine(root, "data", "fnos_photos_all.jsonl");
                modelDirPath.Text = settings.ModelDirPath ?? Path.Combine(root, "models", "models", "face-model-1.0.1");
                detThreshold.Value = Clamp(settings.DetThreshold, detThreshold.Minimum, detThreshold.Maximum, 0.45M);
                onlineThreshold.Value = Clamp(settings.OnlineThreshold, onlineThreshold.Minimum, onlineThreshold.Maximum, 0.64M);
            }
            catch { }
        }

        private void SaveSettings()
        {
            var settings = new Settings
            {
                PythonPath = pythonPath.Text.Trim(),
                PhotoIndexPath = photoIndexPath.Text.Trim(),
                ModelDirPath = modelDirPath.Text.Trim(),
                DetThreshold = detThreshold.Value,
                OnlineThreshold = onlineThreshold.Value
            };
            File.WriteAllText(settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
            Append("设置已保存。");
        }

        private void Append(string text)
        {
            logBox.AppendText(Environment.NewLine + "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + Environment.NewLine);
        }

        private string CreatePowerShellScript(string prefix, string[] lines)
        {
            var logs = Path.Combine(root, "logs");
            Directory.CreateDirectory(logs);
            var path = Path.Combine(logs, prefix + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".ps1");
            File.WriteAllText(path, string.Join(Environment.NewLine, lines), new UTF8Encoding(false));
            return path;
        }

        private void StartPowerShell(string scriptPath)
        {
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\"")
            {
                WorkingDirectory = root,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        private string FindLatestResultsJson()
        {
            var outputs = Path.Combine(root, "outputs");
            if (!Directory.Exists(outputs)) return null;
            var file = Directory.GetFiles(outputs, "results.json", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            return file == null ? null : file.FullName;
        }

        private static string GetString(JsonElement element, string name, string fallback)
        {
            if (!element.TryGetProperty(name, out var value)) return fallback;
            switch (value.ValueKind)
            {
                case JsonValueKind.String:
                    return value.GetString();
                case JsonValueKind.Number:
                    return value.ToString();
                default:
                    return fallback;
            }
        }

        private static decimal Clamp(decimal value, decimal min, decimal max, decimal fallback)
        {
            if (value <= 0) value = fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static string DecimalText(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string FormatSeconds(decimal seconds)
        {
            var span = TimeSpan.FromSeconds((double)seconds);
            if (span.TotalHours >= 1) return span.ToString(@"h\:mm\:ss");
            return span.ToString(@"m\:ss");
        }

        private static string PsSingleQuote(string value)
        {
            return "'" + (value ?? "").Replace("'", "''") + "'";
        }

        private static void OpenFolder(string path)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }

        private static string FindProjectRoot()
        {
            var exeDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var candidates = new System.Collections.Generic.List<string>();
            AddCandidate(candidates, Directory.GetCurrentDirectory());
            AddCandidate(candidates, exeDir);
            var dir = new DirectoryInfo(exeDir);
            for (var i = 0; i < 8 && dir.Parent != null; i++)
            {
                dir = dir.Parent;
                AddCandidate(candidates, dir.FullName);
            }
            foreach (var candidate in candidates.Distinct())
            {
                if (File.Exists(Path.Combine(candidate, "scripts", "run_official_faces_full.ps1"))) return candidate;
            }
            var current = new DirectoryInfo(Directory.GetCurrentDirectory());
            if (string.Equals(current.Name, "dist", StringComparison.OrdinalIgnoreCase) && current.Parent != null) return current.Parent.FullName;
            return current.FullName;
        }

        private static void AddCandidate(System.Collections.Generic.List<string> candidates, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var dir = new DirectoryInfo(path);
            if (string.Equals(dir.Name, "dist", StringComparison.OrdinalIgnoreCase) && dir.Parent != null)
            {
                candidates.Add(dir.Parent.FullName);
            }
            candidates.Add(dir.FullName);
        }
    }

    internal sealed class Settings
    {
        public string PythonPath { get; set; }
        public string PhotoIndexPath { get; set; }
        public string ModelDirPath { get; set; }
        public decimal DetThreshold { get; set; }
        public decimal OnlineThreshold { get; set; }
    }
}
