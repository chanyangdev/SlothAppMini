using System.Text;
using System.Text.RegularExpressions;

namespace SlothAppMini;

public partial class Form1 : Form
{
    public Form1()
    {
        InitializeComponent();
        Text = "SlothApp Mini – Batch Mover";
        Width = 820; Height = 560;

        var lblSrc = new Label { Left = 12, Top = 16, Text = "Source (docs):" };
        var txtSrc = new TextBox { Name = "TxtSrc", Left = 140, Top = 12, Width = 540 };
        var btnSrc = new Button { Left = 690, Top = 10, Text = "Browse..." };

        var lblRoot = new Label { Left = 12, Top = 50, Text = "Customers root:" };
        var txtRoot = new TextBox { Name = "TxtRoot", Left = 140, Top = 46, Width = 540 };
        var btnRoot = new Button { Left = 690, Top = 44, Text = "Browse..." };

        var lblSub = new Label { Left = 12, Top = 84, Text = "Target subfolder:" };
        var txtSub = new TextBox { Name = "TxtSub", Left = 140, Top = 80, Width = 200, Text = "설치완공서류" };

        var chkHousing = new CheckBox { Name = "ChkHousing", Left = 360, Top = 82, Text = "Include 1. 주택", Checked = true };
        var chkBuilding = new CheckBox { Name = "ChkBuilding", Left = 500, Top = 82, Text = "Include 2. 건물", Checked = true };

        var chkDry = new CheckBox { Name = "ChkDry", Left = 12, Top = 116, Text = "Dry run (no file changes)", Checked = true };
        var rdoCopy = new RadioButton { Name = "RdoCopy", Left = 200, Top = 114, Text = "Copy", Checked = true };
        var rdoMove = new RadioButton { Name = "RdoMove", Left = 270, Top = 114, Text = "Move" };

        var btnRun = new Button { Left = 12, Top = 150, Width = 100, Height = 30, Text = "Run" };

        var lv = new ListView { Name = "Lv", Left = 12, Top = 190, Width = 770, Height = 320, View = View.Details, FullRowSelect = true, GridLines = true };
        lv.Columns.Add("Result", 90);
        lv.Columns.Add("File", 260);
        lv.Columns.Add("Customer", 150);
        lv.Columns.Add("Dest", 250);

        Controls.AddRange(new Control[] { lblSrc, txtSrc, btnSrc, lblRoot, txtRoot, btnRoot, lblSub, txtSub, chkHousing, chkBuilding, chkDry, rdoCopy, rdoMove, btnRun, lv });

        btnSrc.Click += (s, e) => { using var f = new FolderBrowserDialog(); if (f.ShowDialog() == DialogResult.OK) txtSrc.Text = f.SelectedPath; };
        btnRoot.Click += (s, e) => { using var f = new FolderBrowserDialog(); if (f.ShowDialog() == DialogResult.OK) txtRoot.Text = f.SelectedPath; };
        btnRun.Click += async (s, e) => await RunAsync(txtSrc.Text, txtRoot.Text, txtSub.Text, chkHousing.Checked, chkBuilding.Checked, (rdoCopy.Checked ? "copy" : "move"), chkDry.Checked, lv);
    }

    private static string NormalizeFileCustomer(string fileName)
    {
        // From "03. 강석녀 설계도면 및 시방서.pdf" -> "강석녀"
        var name = Path.GetFileNameWithoutExtension(fileName);
        // Drop leading number & dot: "03." or "03 -"
        name = Regex.Replace(name, @"^\s*\d{1,3}\s*[\.\-]?\s*", "");
        // Keep up to first whitespace group + the rest start is the doc label; we take the first token before "설계", "도면", "시방서" etc.
        name = Regex.Replace(name, @"\s+(설계|도면|시방서).*", "");
        return name.Trim();
    }

    private static string NormalizeFolderName(string customerFolder)
    {
        // Remove any parentheses content: "강석녀(이유원 신청)" -> "강석녀"
        var noParen = Regex.Replace(customerFolder, @"\s*\(.*\)\s*", "");
        // Collapse spaces
        return Regex.Replace(noParen, @"\s+", " ").Trim();
    }

    private static IEnumerable<string> EnumerateCustomerFolders(string root, bool includeHousing, bool includeBuilding)
    {
        if (!Directory.Exists(root)) yield break;
        if (includeHousing)
        {
            var p = Path.Combine(root, "1. 주택");
            if (Directory.Exists(p))
                foreach (var d in Directory.EnumerateDirectories(p)) yield return d;
        }
        if (includeBuilding)
        {
            var p = Path.Combine(root, "2. 건물");
            if (Directory.Exists(p))
                foreach (var d in Directory.EnumerateDirectories(p)) yield return d;
        }
    }

    private static string? FindCustomerHome(string customersRoot, bool inclHousing, bool inclBuilding, string customerNameNormalized)
    {
        foreach (var dir in EnumerateCustomerFolders(customersRoot, inclHousing, inclBuilding))
        {
            var leaf = Path.GetFileName(dir);
            var norm = NormalizeFolderName(leaf);
            if (string.Equals(norm, customerNameNormalized, StringComparison.OrdinalIgnoreCase))
                return dir;
        }
        return null;
    }

    private async Task RunAsync(string source, string customersRoot, string targetSub, bool inclHousing, bool inclBuilding, string mode, bool dryRun, ListView lv)
    {
        lv.Items.Clear();
        if (!Directory.Exists(source) || !Directory.Exists(customersRoot) || string.IsNullOrWhiteSpace(targetSub))
        {
            MessageBox.Show("Check paths and subfolder name.");
            return;
        }

        var files = Directory.EnumerateFiles(source, "*.pdf", SearchOption.TopDirectoryOnly).ToList();
        if (files.Count == 0) { MessageBox.Show("No PDFs in source."); return; }

        var moves = new List<(string Kind, string File, string Customer, string Dest)>();
        var desktopLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                                      $"SlothMiniLog_{DateTime.Now:yyyyMMdd_HHmm}.csv");

        await Task.Run(() =>
        {
            foreach (var f in files)
            {
                var custFromFile = NormalizeFileCustomer(Path.GetFileName(f));
                if (string.IsNullOrWhiteSpace(custFromFile))
                {
                    moves.Add(("Skip-NoName", Path.GetFileName(f), "", ""));
                    continue;
                }

                var home = FindCustomerHome(customersRoot, inclHousing, inclBuilding, custFromFile);
                if (home == null)
                {
                    moves.Add(("Skip-NoMatch", Path.GetFileName(f), custFromFile, ""));
                    continue;
                }

                var destDir = Path.Combine(home, targetSub);
                var finalPath = Path.Combine(destDir, Path.GetFileName(f));
                if (dryRun)
                {
                    moves.Add(("Preview", Path.GetFileName(f), Path.GetFileName(home), finalPath));
                    continue;
                }

                Directory.CreateDirectory(destDir);
                try
                {
                    if (File.Exists(finalPath))
                    {
                        // unique suffix
                        var baseName = Path.GetFileNameWithoutExtension(finalPath);
                        var ext = Path.GetExtension(finalPath);
                        var i = 1;
                        var candidate = finalPath;
                        while (File.Exists(candidate))
                        {
                            candidate = Path.Combine(destDir, $"{baseName} ({i++}){ext}");
                        }
                        finalPath = candidate;
                    }
                    if (mode == "copy") File.Copy(f, finalPath, false);
                    else File.Move(f, finalPath);
                    moves.Add(((mode == "copy") ? "Copied" : "Moved", Path.GetFileName(f), Path.GetFileName(home), finalPath));
                }
                catch (Exception ex)
                {
                    moves.Add(("Error", Path.GetFileName(f), Path.GetFileName(home), ex.Message));
                }
            }
        });

        // to UI + CSV
        foreach (var m in moves)
        {
            var item = new ListViewItem(new[] { m.Kind, m.File, m.Customer, m.Dest });
            if (m.Kind.StartsWith("Skip")) item.ForeColor = Color.DarkOrange;
            if (m.Kind == "Error") item.ForeColor = Color.Red;
            lv.Items.Add(item);
        }
        // CSV
        var sb = new StringBuilder();
        sb.AppendLine("Time,Kind,File,Customer,Destination");
        var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        foreach (var m in moves) sb.AppendLine($"{now},{m.Kind},\"{m.File}\",\"{m.Customer}\",\"{m.Dest}\"");
        File.WriteAllText(desktopLog, sb.ToString(), Encoding.UTF8);

        var done = moves.Count(x => x.Kind is "Copied" or "Moved");
        var skip = moves.Count(x => x.Kind.StartsWith("Skip"));
        var err = moves.Count(x => x.Kind == "Error");
        MessageBox.Show($"{(dryRun ? "Preview" : "Done")}.\n{(mode == "copy" ? "Copied" : "Moved")}: {done}  |  Skipped: {skip}  |  Errors: {err}\nLog: {desktopLog}");
    }
}
