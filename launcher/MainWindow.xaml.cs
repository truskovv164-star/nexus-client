using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.IO.Compression;
using System.Windows;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ProcessBuilder;

namespace NexusLauncher;

public partial class MainWindow : Window
{
    private const string MinecraftVersion = "1.21.11";
    private const string ModUrl = "https://raw.githubusercontent.com/truskovv164-star/nexus-client/main/files/nexus-visual-0.1.2.jar";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly string _minecraftDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
    private readonly string _gameDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", "instances", "NEXUS-1.21.11-Fabric");
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        GamePathText.Text = _gameDirectory;
        Directory.CreateDirectory(_gameDirectory);
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "mods"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "resourcepacks"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "shaderpacks"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "config"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "screenshots"));
    }

    private void RamSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RamLabel != null)
            RamLabel.Text = $"{(int)RamSlider.Value} MB";
    }

    private async void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var nickname = NicknameBox.Text.Trim();
        if (nickname.Length is < 3 or > 16 ||
            nickname.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            MessageBox.Show("Ник должен содержать 3–16 символов: латинские буквы, цифры или _.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusy(true);
        try
        {
            Directory.CreateDirectory(_gameDirectory);
            var path = new MinecraftPath(_gameDirectory);
            var launcher = new MinecraftLauncher(path);

            SetStatus("Подготовка Minecraft 1.21.11...");
            Progress.Value = 5;
            await launcher.InstallAsync(MinecraftVersion);

            SetStatus("Установка Fabric Loader...");
            Progress.Value = 30;
            var fabric = new FabricInstaller(Http);
            var fabricVersion = await fabric.Install(MinecraftVersion, path);

            SetStatus("Загрузка NEXUS VISUAL 0.1.2...");
            Progress.Value = 55;
            var modsDirectory = Path.Combine(_gameDirectory, "mods");
            Directory.CreateDirectory(modsDirectory);
            var modPath = Path.Combine(modsDirectory, "nexus-visual-0.1.2.jar");
            await DownloadAndVerifyModAsync(modPath);

            SetStatus("Проверка игровых файлов...");
            Progress.Value = 75;
            await launcher.InstallAsync(fabricVersion);

            SetStatus("Запуск Minecraft...");
            Progress.Value = 95;
            var options = new MLaunchOption
            {
                Session = MSession.CreateOfflineSession(nickname),
                MaximumRamMb = (int)RamSlider.Value
            };

            var process = await launcher.BuildProcessAsync(fabricVersion, options);
            process.Start();
            Progress.Value = 100;
            SetStatus($"Игра запущена под ником {nickname}.");
            await Task.Delay(1800);
            Close();
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось запустить игру.");
            MessageBox.Show(
                "Ошибка запуска NEXUS:\n\n" + ex.Message +
                "\n\nПроверь подключение к интернету и наличие Java 21. " +
                "Существующие файлы .minecraft лаунчер не удаляет.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Error);
            SetBusy(false);
        }
    }

    private static async Task DownloadAndVerifyModAsync(string destination)
    {
        using var response = await Http.GetAsync(ModUrl, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        var temporary = destination + ".download";
        await using (var input = await response.Content.ReadAsStreamAsync())
        await using (var output = File.Create(temporary))
            await input.CopyToAsync(output);

        var fileInfo = new FileInfo(temporary);
        if (fileInfo.Length != 98901)
        {
            File.Delete(temporary);
            throw new InvalidDataException("Размер NEXUS VISUAL не совпал с опубликованным файлом. Установка отменена.");
        }

        try
        {
            using var archive = ZipFile.OpenRead(temporary);
            if (archive.Entries.Count == 0 || !archive.Entries.Any(e => e.FullName.EndsWith(".class", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Файл не похож на корректный Java-мод.");
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }

        File.Move(temporary, destination, true);
    }

    private void FolderButton_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_gameDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = _gameDirectory,
            UseShellExecute = true
        });
    }

    private void ModsFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var modsDirectory = Path.Combine(_gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        Process.Start(new ProcessStartInfo { FileName = modsDirectory, UseShellExecute = true });
    }

    private void ModsButton_Click(object sender, RoutedEventArgs e)
    {
        new ModrinthWindow(_gameDirectory, ModrinthContentType.Mods) { Owner = this }.ShowDialog();
    }

    private void ResourcePacksButton_Click(object sender, RoutedEventArgs e)
    {
        new ModrinthWindow(_gameDirectory, ModrinthContentType.ResourcePacks) { Owner = this }.ShowDialog();
    }

    private void SetStatus(string value) => Dispatcher.Invoke(() => StatusText.Text = value);

    private void SetBusy(bool value)
    {
        _busy = value;
        PlayButton.IsEnabled = !value;
        FolderButton.IsEnabled = !value;
        ModsFolderButton.IsEnabled = !value;
        NicknameBox.IsEnabled = !value;
        RamSlider.IsEnabled = !value;
        PlayButton.Content = value ? "УСТАНОВКА..." : "УСТАНОВИТЬ И PLAY";
    }
}