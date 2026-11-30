using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows.Forms;

[assembly: AssemblyProduct("CloverPit — Українська локалізація")]
[assembly: AssemblyTitle("CloverPit UA")]
[assembly: AssemblyFileVersion("1.0.7.0")]

internal static class CloverPitUA
{
    private const string Build = "22785177";
    private const string Version = "v1.0.7";
    private const string Backup = "CloverPit-UA-backup";

    private sealed class Edit
    {
        public long Offset;
        public int Remove;
        public byte[] Insert;
    }

    private sealed class Patch
    {
        public string RelativePath;
        public byte[] Original;
        public byte[] Ukrainian;
        public byte[][] Previous;
        public Edit[] Edits;
    }

    private sealed class Target
    {
        public Patch Patch;
        public string Path;
        public byte[] InitialHash;

        public bool IsCurrent { get { return InitialHash.SequenceEqual(Patch.Ukrainian); } }
        public bool IsOriginal { get { return InitialHash.SequenceEqual(Patch.Original); } }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0)
        {
            try
            {
                if (args.Length > 2 || (args[0] != "--check" && args[0] != "--install" && args[0] != "--restore"))
                    throw new ArgumentException("Параметри: --check, --install або --restore; далі шлях до папки гри.");
                string folder = args.Length == 2 ? args[1] : FindCloverPit();
                Console.WriteLine(args[0] == "--check" ? Inspect(folder) : Change(folder, args[0] == "--restore"));
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (Form window = new Form())
        {
            window.Text = "CloverPit — українська локалізація " + Version;
            window.ClientSize = new Size(600, 238);
            window.StartPosition = FormStartPosition.CenterScreen;
            window.FormBorderStyle = FormBorderStyle.FixedDialog;
            window.MaximizeBox = false;
            window.Font = new Font("Segoe UI", 10);

            var heading = new Label { Text = "Українська для CloverPit", Font = new Font("Segoe UI", 16, FontStyle.Bold),
                AutoSize = true, Location = new Point(20, 14) };
            var summary = new Label { Text = "Steam, збірка " + Build + " · основна гра та Unholy Fusion",
                AutoSize = true, Location = new Point(21, 50) };
            var label = new Label { Text = "Папка гри", AutoSize = true, Location = new Point(20, 84) };
            var path = new TextBox { Text = FindCloverPit(), Location = new Point(20, 110), Width = 464 };
            var browse = new Button { Text = "Огляд…", Location = new Point(490, 108), Size = new Size(90, 31) };
            var note = new Label { Text = "Закрийте гру перед встановленням або відновленням.",
                AutoSize = true, Location = new Point(20, 148) };
            var install = new Button { Text = "Встановити", Location = new Point(20, 180), Size = new Size(135, 36) };
            var restore = new Button { Text = "Відновити оригінал", Location = new Point(163, 180), Size = new Size(177, 36) };
            var status = new Button { Text = "Перевірити файли", Location = new Point(425, 180), Size = new Size(155, 36) };

            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog { Description = "Виберіть папку з CloverPit.exe",
                    SelectedPath = path.Text, ShowNewFolderButton = false })
                    if (dialog.ShowDialog(window) == DialogResult.OK)
                        path.Text = dialog.SelectedPath;
            };
            install.Click += delegate { Run(window, () => Change(path.Text, false)); };
            restore.Click += delegate { Run(window, () => Change(path.Text, true)); };
            status.Click += delegate { Run(window, () => Inspect(path.Text)); };
            window.AcceptButton = install;
            window.Controls.AddRange(new Control[] { heading, summary, label, path, browse, note, install, restore, status });
            Application.Run(window);
        }
        return 0;
    }

    private static void Run(Form window, Func<string> command)
    {
        try
        {
            window.UseWaitCursor = true;
            string message = command();
            window.UseWaitCursor = false;
            MessageBox.Show(window, message, "CloverPit UA", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error)
        {
            window.UseWaitCursor = false;
            MessageBox.Show(window, error.Message, "CloverPit UA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static ICollection<Patch> ReadPatches()
    {
        using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("clover-ua.patch.gz"))
        using (var gzip = new GZipStream(resource, CompressionMode.Decompress))
        using (var reader = new BinaryReader(gzip, Encoding.UTF8))
        {
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "CLU3" || reader.ReadInt32() != 5)
                throw new InvalidDataException("Пакет локалізації пошкоджений.");
            var patches = new List<Patch>();
            for (int i = 0; i < 5; i++)
            {
                var patch = new Patch {
                    RelativePath = reader.ReadString(),
                    Original = reader.ReadBytes(32),
                    Ukrainian = reader.ReadBytes(32),
                    Previous = new byte[reader.ReadByte()][]
                };
                for (int version = 0; version < patch.Previous.Length; version++)
                    patch.Previous[version] = reader.ReadBytes(32);
                patch.Edits = new Edit[reader.ReadInt32()];
                for (int j = 0; j < patch.Edits.Length; j++)
                {
                    long offset = reader.ReadInt64();
                    int removed = reader.ReadInt32();
                    int added = reader.ReadInt32();
                    patch.Edits[j] = new Edit { Offset = offset, Remove = removed, Insert = reader.ReadBytes(added) };
                    if (patch.Edits[j].Insert.Length != added)
                        throw new EndOfStreamException("Пакет локалізації неповний.");
                }
                patches.Add(patch);
            }
            return patches;
        }
    }

    private static string FindCloverPit()
    {
        string fallback = "";
        foreach (string steamRoot in SteamRoots())
        {
            foreach (string library in SteamLibraries(steamRoot))
            {
                string steamApps = Path.Combine(library, "steamapps");
                string game = Path.Combine(steamApps, "common", "CloverPit");
                if (!File.Exists(Path.Combine(game, "CloverPit.exe")) ||
                    !Directory.Exists(Path.Combine(game, "CloverPit_Data")))
                    continue;
                if (fallback.Length == 0)
                    fallback = game;
                string manifest = Path.Combine(steamApps, "appmanifest_3314790.acf");
                string build = Regex.Match(ReadSteamFile(manifest), @"""buildid""\s*""(?<id>\d+)""").Groups["id"].Value;
                if (build == Build)
                    return game;
            }
        }
        return fallback;
    }

    private static IEnumerable<string> SteamRoots()
    {
        var paths = new List<string>
        {
            ReadSteamLocation(RegistryHive.CurrentUser, "SteamPath"),
            ReadSteamLocation(RegistryHive.LocalMachine, "InstallPath")
        };
        foreach (var directory in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string programFiles = Environment.GetFolderPath(directory);
            if (programFiles.Length > 0)
                paths.Add(Path.Combine(programFiles, "Steam"));
        }
        return paths.Where(Directory.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string ReadSteamLocation(RegistryHive hive, string name)
    {
        try
        {
            using (RegistryKey registry = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32))
            using (RegistryKey steam = registry.OpenSubKey(@"Software\Valve\Steam"))
                return steam == null ? null : steam.GetValue(name) as string;
        }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }

    private static IEnumerable<string> SteamLibraries(string steamRoot)
    {
        yield return steamRoot;
        string list = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        const string line = @"(?im)^\s*""(?:path|\d+)""\s*""(?<dir>(?:\\.|[^""\\\r\n])*)""\s*$";
        foreach (Match match in Regex.Matches(ReadSteamFile(list), line))
        {
            string directory = match.Groups["dir"].Value.Replace(@"\\", @"\");
            if (Path.IsPathRooted(directory) && Directory.Exists(directory) &&
                !String.Equals(directory, steamRoot, StringComparison.OrdinalIgnoreCase))
                yield return directory;
        }
    }

    private static string ReadSteamFile(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    private static string GameRoot(string folder)
    {
        if (String.IsNullOrWhiteSpace(folder))
            throw new ArgumentException("Укажіть папку з CloverPit.exe.");
        string root = Path.GetFullPath(folder.Trim().Trim('"'));
        if (!File.Exists(Path.Combine(root, "CloverPit.exe")) || !Directory.Exists(Path.Combine(root, "CloverPit_Data")))
            throw new DirectoryNotFoundException("Виберіть папку, в якій лежать CloverPit.exe та CloverPit_Data.");
        return root;
    }

    private static List<Target> GetTargets(string root)
    {
        var files = new List<Target>();
        string data = Path.Combine(root, "CloverPit_Data") + Path.DirectorySeparatorChar;
        foreach (Patch patch in ReadPatches())
        {
            string filename = Path.GetFullPath(Path.Combine(data, patch.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!filename.StartsWith(data, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Неприпустимий шлях у пакеті локалізації.");
            if (!File.Exists(filename))
                throw new FileNotFoundException("У папці гри бракує файла " + patch.RelativePath + ".");
            var target = new Target { Path = filename, Patch = patch, InitialHash = HashFile(filename) };
            if (!target.IsCurrent && !target.IsOriginal && !patch.Previous.Any(hash => target.InitialHash.SequenceEqual(hash)))
                throw new InvalidDataException("Версія файла " + patch.RelativePath +
                    " не відповідає збірці Steam " + Build + ". Перевірку перервано до заміни файлів. Можлива інша версія гри або встановлений мод.");
            files.Add(target);
        }
        return files;
    }

    private static string Inspect(string folder)
    {
        List<Target> files = GetTargets(GameRoot(folder));
        if (files.All(target => target.IsCurrent))
            return "Українізатор " + Version + " встановлено. У грі виберіть «Українська».";
        if (files.All(target => target.IsOriginal))
            return "Оригінальні файли збірки " + Build + " пройшли перевірку. Можна встановлювати.";
        return "Знайдено попередню або частково встановлену локалізацію. Натисніть «Встановити», щоб оновити до " + Version + ".";
    }

    private static string Change(string folder, bool restore)
    {
        string root = GameRoot(folder);
        EnsureGameClosed();
        string backupRoot = Path.Combine(root, Backup);
        string lockFile = Path.Combine(root, "CloverPit-UA.lock");
        using (var guard = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                                          4096, FileOptions.DeleteOnClose))
        {
            List<Target> selected = GetTargets(root).Where(target => !(restore ? target.IsOriginal : target.IsCurrent)).ToList();
            if (selected.Count == 0)
                return restore ? "Гра вже використовує оригінальні файли." : "Українізатор уже встановлено. У грі виберіть «Українська».";
            StageAndCommit(root, backupRoot, selected, restore);
        }
        return restore
            ? "Оригінальні файли гри відновлено."
            : "Українізатор встановлено. Запустіть CloverPit і виберіть «Українська» в налаштуваннях мови.";
    }

    private static void StageAndCommit(string root, string backupRoot, List<Target> targets, bool restore)
    {
        string work = Path.Combine(root, "CloverPit-UA-" + Guid.NewGuid().ToString("N"));
        string[] staged = targets.Select((target, index) => Path.Combine(work, index + ".new")).ToArray();
        string[] prior = targets.Select((target, index) => Path.Combine(work, index + ".old")).ToArray();
        var committed = new List<int>();
        bool preserveStage = false;
        Directory.CreateDirectory(work);
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                Target target = targets[i];
                string backupFile = Path.Combine(backupRoot, target.Patch.RelativePath);
                if (target.IsOriginal && !File.Exists(backupFile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backupFile));
                    string copy = Path.Combine(work, i + ".backup");
                    File.Copy(target.Path, copy);
                    if (!HashFile(copy).SequenceEqual(target.Patch.Original))
                        throw new InvalidDataException("Оригінальний файл змінився під час резервного копіювання.");
                    File.Move(copy, backupFile);
                }
                if (!File.Exists(backupFile) || !HashFile(backupFile).SequenceEqual(target.Patch.Original))
                    throw new InvalidDataException("Потрібна справна резервна копія " + target.Patch.RelativePath +
                        ". Оригінал можна відновити перевіркою цілісності файлів у Steam.");
                if (restore)
                    File.Copy(backupFile, staged[i]);
                else
                    BuildFile(target.Patch, backupFile, staged[i]);

                if (!HashFile(staged[i]).SequenceEqual(restore ? target.Patch.Original : target.Patch.Ukrainian))
                    throw new InvalidDataException("Контрольна сума не збіглася для " + target.Patch.RelativePath + ".");
            }

            for (int i = 0; i < targets.Count; i++)
            {
                EnsureGameClosed();
                Target target = targets[i];
                if (!HashFile(target.Path).SequenceEqual(target.InitialHash))
                    throw new IOException("Файл " + target.Patch.RelativePath + " змінився під час роботи.");
                File.Replace(staged[i], target.Path, prior[i], true);
                committed.Add(i);
            }
        }
        catch (Exception error)
        {
            foreach (int index in Enumerable.Reverse(committed))
            {
                try { File.Replace(prior[index], targets[index].Path, null, true); }
                catch (IOException) { preserveStage = true; }
                catch (UnauthorizedAccessException) { preserveStage = true; }
            }
            if (preserveStage)
                throw new IOException(error.Message + "\n\nКопії для відновлення: " + work, error);
            throw;
        }
        finally
        {
            if (!preserveStage)
            {
                foreach (string filename in Directory.EnumerateFiles(work))
                    File.Delete(filename);
                Directory.Delete(work);
            }
        }
    }

    private static void BuildFile(Patch patch, string source, string filename)
    {
        var buffer = new byte[128 * 1024];
        using (var input = File.OpenRead(source))
        using (var output = new FileStream(filename, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            foreach (Edit edit in patch.Edits)
            {
                if (edit.Offset < input.Position || edit.Remove < 0 || edit.Offset + edit.Remove > input.Length)
                    throw new InvalidDataException("Пошкоджені дані заміни для " + patch.RelativePath + ".");
                CopyBytes(input, output, edit.Offset - input.Position, buffer);
                output.Write(edit.Insert, 0, edit.Insert.Length);
                input.Position += edit.Remove;
            }
            CopyBytes(input, output, input.Length - input.Position, buffer);
            output.Flush(true);
        }
    }

    private static void CopyBytes(Stream input, Stream output, long count, byte[] buffer)
    {
        while (count > 0)
        {
            int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (read == 0)
                throw new EndOfStreamException("Ігровий файл закінчився раніше, ніж очікувалось.");
            output.Write(buffer, 0, read);
            count -= read;
        }
    }

    private static byte[] HashFile(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return sha.ComputeHash(stream);
    }

    private static void EnsureGameClosed()
    {
        Process[] running = Process.GetProcessesByName("CloverPit");
        foreach (Process process in running)
            process.Dispose();
        if (running.Length != 0)
            throw new InvalidOperationException("Закрийте CloverPit і повторіть дію.");
    }
}
