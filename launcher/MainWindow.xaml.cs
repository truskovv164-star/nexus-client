using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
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
    private const string ExpectedSha256 = "b7db77569bea74b9acb96ef5d2179ccc0cfd31e7";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly string _gameDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        GamePathText.Text = _gameDirectory;
        Directory.CreateDirectory(_gameDirectory);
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

        var bytes = await File.ReadAllBytesAsync(temporary);
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(actualHash, ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temporary);
            throw new InvalidDataException("Контрольная сумма NEXUS VISUAL не совпала. Файл не установлен.");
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

    private void SetStatus(string value) => Dispatcher.Invoke(() => StatusText.Text = value);

    private void SetBusy(bool value)
    {
        _busy = value;
        PlayButton.IsEnabled = !value;
        FolderButton.IsEnabled = !value;
        NicknameBox.IsEnabled = !value;
        RamSlider.IsEnabled = !value;
        PlayButton.Content = value ? "УСТАНОВКА..." : "УСТАНОВИТЬ И PLAY";
    }
}