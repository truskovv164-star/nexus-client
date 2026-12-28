using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    private readonly string _gameDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", "instances", "NEXUS-1.21.11-Fabric");
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXUS Launcher", "settings.json");
    private bool _busy;
    private bool _licenseValid;
    private bool _loadingSettings;
    private bool _changingTheme;

    private sealed class LauncherSettings
    {
        public string Theme { get; set; } = "violet";
        public bool Snow { get; set; }
        public bool Music { get; set; }
    }

    private LauncherSettings _settings = new();

    public MainWindow()
    {
        InitializeComponent();
        HomeNav.IsChecked = true;
        GamePathText.Text = _gameDirectory;
        Directory.CreateDirectory(_gameDirectory);
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "mods"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "resourcepacks"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "shaderpacks"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "config"));
        Directory.CreateDirectory(Path.Combine(_gameDirectory, "screenshots"));

        ModsHost.Content = new ModrinthWindow(_gameDirectory, ModrinthContentType.Mods);
        ResourcePacksHost.Content = new ModrinthWindow(_gameDirectory, ModrinthContentType.ResourcePacks);

        LoadSettings();
        PlayButton.IsEnabled = false;
    }

    private void LoadSettings()
    {
        _loadingSettings = true;
        try
        {
            if (File.Exists(_settingsPath))
                _settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(_settingsPath)) ?? new LauncherSettings();
        }
        catch
        {
            _settings = new LauncherSettings();
        }

        var index = _settings.Theme switch { "blue" => 1, "green" => 2, "rose" => 3, _ => 0 };
        ThemeSelector.SelectedIndex = index;
        SettingsThemeSelector.SelectedIndex = index;
        SnowToggle.IsChecked = _settings.Snow;
        MusicToggle.IsChecked = _settings.Music;
        ApplyTheme(_settings.Theme);
        _loadingSettings = false;

        if (_settings.Snow) SnowCanvas.Opacity = 1;
        if (_settings.Music)
        {
            try { SeasonalAudio.Play(); }
            catch (Exception ex) { StatusText.Text = "Не удалось включить музыку: " + ex.Message; }
        }
    }

    private void SaveSettings()
    {
        if (_loadingSettings) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось сохранить настройки: " + ex.Message);
        }
    }

    private void ApplyTheme(string theme)
    {
        var colors = theme switch
        {
            "blue" => ("#07121D", "#142538", "#398BFF", "#91C5FF"),
            "green" => ("#071611", "#14291F", "#22A879", "#79E2B8"),
            "rose" => ("#190D17", "#2B1729", "#D65B9D", "#FFA7D2"),
            _ => ("#090D18", "#171C2D", "#806BFF", "#B8ADFF")
        };
        Application.Current.Resources["WindowBrush"] = Brush(colors.Item1);
        Application.Current.Resources["PanelBrush"] = Brush(colors.Item2);
        Application.Current.Resources["AccentBrush"] = Brush(colors.Item3);
        Application.Current.Resources["AccentTextBrush"] = Brush(colors.Item4);
        Application.Current.Resources["TextBrush"] = Brush("#F3F5FC");
    }

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_changingTheme || sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;
        var theme = item.Tag?.ToString() ?? "violet";
        _changingTheme = true;
        var index = combo.SelectedIndex;
        if (ThemeSelector != combo) ThemeSelector.SelectedIndex = index;
        if (SettingsThemeSelector != combo) SettingsThemeSelector.SelectedIndex = index;
        _changingTheme = false;
        _settings.Theme = theme;
        ApplyTheme(theme);
        SaveSettings();
    }

    private void Navigation_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton button || button.Tag is null) return;
        var page = button.Tag.ToString();
        HomePage.Visibility = page == "0" ? Visibility.Visible : Visibility.Collapsed;
        ModsPage.Visibility = page == "1" ? Visibility.Visible : Visibility.Collapsed;
        ResourcePacksPage.Visibility = page == "2" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == "3" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        OrbOne.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-25, 45, TimeSpan.FromSeconds(15)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        OrbOne.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(25, -35, TimeSpan.FromSeconds(19)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        OrbTwo.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(35, -55, TimeSpan.FromSeconds(18)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        OrbTwo.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-25, 40, TimeSpan.FromSeconds(14)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        CreateSnow();
        if (_settings.Snow)
            SnowCanvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)));
        await CheckLicenseAsync();
    }

    private void CreateSnow()
    {
        SnowCanvas.Children.Clear();
        var random = new Random(2112);
        var width = Math.Max(ActualWidth, 980);
        var height = Math.Max(ActualHeight, 660);
        for (var i = 0; i < 38; i++)
        {
            var flake = new TextBlock
            {
                Text = i % 4 == 0 ? "✧" : "❄",
                FontSize = random.Next(9, 19),
                Foreground = new SolidColorBrush(Color.FromArgb((byte)random.Next(70, 165), 225, 238, 255)),
                RenderTransform = new TranslateTransform(),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(flake, random.NextDouble() * width);
            Canvas.SetTop(flake, 0);
            SnowCanvas.Children.Add(flake);
            var transform = (TranslateTransform)flake.RenderTransform;
            transform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(-80, height + 80, TimeSpan.FromSeconds(random.Next(9, 19)))
                {
                    BeginTime = TimeSpan.FromSeconds(random.NextDouble() * 12),
                    RepeatBehavior = RepeatBehavior.Forever
                });
            transform.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-22, 22, TimeSpan.FromSeconds(random.Next(3, 7)))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(random.NextDouble() * 3)
                });
        }
    }

    private void SnowToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (SnowToggle is null) return;
        _settings.Snow = SnowToggle.IsChecked == true;
        SnowCanvas.BeginAnimation(OpacityProperty,
            new DoubleAnimation(SnowCanvas.Opacity, _settings.Snow ? 1 : 0, TimeSpan.FromMilliseconds(450)));
        SaveSettings();
    }

    private void MusicToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (MusicToggle is null) return;
        _settings.Music = MusicToggle.IsChecked == true;
        try
        {
            if (_settings.Music) SeasonalAudio.Play();
            else SeasonalAudio.Stop();
        }
        catch (Exception ex)
        {
            _settings.Music = false;
            MusicToggle.IsChecked = false;
            SetStatus("Не удалось включить музыку: " + ex.Message);
        }
        SaveSettings();
    }

    private async Task CheckLicenseAsync()
    {
        LicenseStatusText.Text = "Проверяем лицензию...";
        var result = await LicenseService.ValidateAsync();
        _licenseValid = result.Valid;
        LicenseStatusText.Text = result.Valid && result.ExpiresAt.HasValue
            ? $"Активна до {result.ExpiresAt.Value.ToLocalTime():dd.MM.yyyy HH:mm}. {result.Message}"
            : result.Message;
        PlayButton.IsEnabled = _licenseValid && !_busy;
    }

    private async void ActivateLicenseButton_Click(object sender, RoutedEventArgs e)
    {
        ActivateLicenseButton.IsEnabled = false;
        LicenseStatusText.Text = "Активируем ключ и привязываем его к этому компьютеру...";
        try
        {
            var result = await LicenseService.ActivateAsync(LicenseKeyBox.Text);
            _licenseValid = result.Valid;
            LicenseStatusText.Text = result.Valid && result.ExpiresAt.HasValue
                ? $"Лицензия активна до {result.ExpiresAt.Value.ToLocalTime():dd.MM.yyyy HH:mm}."
                : result.Message;
            PlayButton.IsEnabled = _licenseValid && !_busy;
            if (result.Valid) LicenseKeyBox.Clear();
        }
        catch (Exception ex)
        {
            _licenseValid = false;
            LicenseStatusText.Text = "Ошибка активации: " + ex.Message;
            PlayButton.IsEnabled = false;
        }
        finally
        {
            ActivateLicenseButton.IsEnabled = true;
        }
    }

    private async void CreateLicenseButton_Click(object sender, RoutedEventArgs e)
    {
        CreateLicenseButton.IsEnabled = false;
        AdminLicenseStatusText.Text = "Создаём ключ на сервере...";
        CreatedLicenseKeyBox.Clear();
        try
        {
            var durationDays = LicenseDurationSelector.SelectedIndex == 1 ? 90 : 30;
            var result = await LicenseService.CreateLicenseAsync(AdminSecretBox.Password, durationDays);
            if (result.Success)
            {
                CreatedLicenseKeyBox.Text = result.Key;
                AdminLicenseStatusText.Text = result.ExpiresAt.HasValue
                    ? $"Готово. Действует до {result.ExpiresAt.Value.ToLocalTime():dd.MM.yyyy HH:mm}. Передай этот ключ покупателю."
                    : result.Message;
                AdminSecretBox.Clear();
            }
            else
            {
                AdminLicenseStatusText.Text = result.Message;
            }
        }
        catch (Exception ex)
        {
            AdminLicenseStatusText.Text = "Ошибка создания ключа: " + ex.Message;
        }
        finally
        {
            CreateLicenseButton.IsEnabled = true;
        }
    }

    private void CopyCreatedLicenseButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(CreatedLicenseKeyBox.Text))
        {
            Clipboard.SetText(CreatedLicenseKeyBox.Text);
            AdminLicenseStatusText.Text = "Ключ скопирован. Теперь отправь его покупателю.";
        }
    }

    private void RamSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RamLabel != null)
            RamLabel.Text = $"{(int)RamSlider.Value} MB";
    }

    private async void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var license = await LicenseService.ValidateAsync();
        _licenseValid = license.Valid;
        LicenseStatusText.Text = license.Valid && license.ExpiresAt.HasValue
            ? $"Лицензия активна до {license.ExpiresAt.Value.ToLocalTime():dd.MM.yyyy HH:mm}."
            : license.Message;
        if (!license.Valid)
        {
            PlayButton.IsEnabled = false;
            MessageBox.Show("Для запуска NEXUS нужна действующая месячная лицензия.\n\n" + license.Message,
                "NEXUS — лицензия", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var nickname = NicknameBox.Text.Trim();
        if (nickname.Length is < 3 or > 16 ||
            nickname.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            MessageBox.Show("Ник должен содержать 3–16 символов: латинские буквы, цифры или _.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusy(true);
        var launchPhase = "Подготовка папки игры";
        try
        {
            Directory.CreateDirectory(_gameDirectory);
            var path = new MinecraftPath(_gameDirectory);
            var launcher = new MinecraftLauncher(path);

            launchPhase = "Установка Minecraft 1.21.11 (version manifest)";
            SetStatus("Подготовка Minecraft 1.21.11...");
            Progress.Value = 5;
            await InstallWithManifestRetryAsync(() => launcher.InstallAsync(MinecraftVersion), MinecraftVersion);

            launchPhase = "Установка Fabric Loader";
            SetStatus("Установка Fabric Loader...");
            Progress.Value = 30;
            var fabric = new FabricInstaller(Http);
            var fabricVersion = await fabric.Install(MinecraftVersion, path);

            launchPhase = "Загрузка мода NEXUS VISUAL";
            SetStatus("Загрузка NEXUS VISUAL 0.1.2...");
            Progress.Value = 55;
            var modsDirectory = Path.Combine(_gameDirectory, "mods");
            Directory.CreateDirectory(modsDirectory);
            var modPath = Path.Combine(modsDirectory, "nexus-visual-0.1.2.jar");
            await DownloadAndVerifyModAsync(modPath);
            RemoveObsoleteNexusVisualMods(modsDirectory, modPath);

            launchPhase = "Проверка игровых файлов Minecraft/Fabric";
            SetStatus("Проверка игровых файлов...");
            Progress.Value = 75;
            await InstallWithManifestRetryAsync(() => launcher.InstallAsync(fabricVersion), fabricVersion);

            launchPhase = "Формирование и запуск процесса Minecraft";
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
            App.LogException("GAME LAUNCH FAILED", $"Этап: {launchPhase}\nПапка игры: {_gameDirectory}\nВерсия Minecraft: {MinecraftVersion}\n{ex}");
            SetStatus("Не удалось запустить игру.");
            MessageBox.Show(
                "Ошибка запуска NEXUS:\n\n" + ex.Message +
                "\n\nПолный журнал: " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXUS Launcher", "launcher.log") +
                "\n\nПроверь подключение к интернету и наличие Java 21. " +
                "Существующие файлы .minecraft лаунчер не удаляет.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Error);
            SetBusy(false);
        }
    }


    private static async Task InstallWithManifestRetryAsync(Func<ValueTask> install, string version)
    {
        const int maxAttempts = 6;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await install();
                return;
            }
            catch (IOException ex) when (
                ex.Message.Contains("version_manifest_v2.json", StringComparison.OrdinalIgnoreCase) &&
                attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(attempt * 2, 10)));
            }
        }
    }

    private static async Task DownloadAndVerifyModAsync(string destination)
    {
        using var response = await Http.GetAsync(ModUrl, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        var temporary = destination + ".download";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync())
            await using (var output = File.Create(temporary))
                await input.CopyToAsync(output);

            if (new FileInfo(temporary).Length < 2048)
                throw new InvalidDataException("Скачанный файл слишком маленький и не похож на мод.");

            using var archive = ZipFile.OpenRead(temporary);
            if (archive.Entries.Count == 0 ||
                !archive.Entries.Any(entry => entry.FullName.EndsWith(".class", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Файл не является корректным JAR-модом.");

            File.Move(temporary, destination, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void RemoveObsoleteNexusVisualMods(string modsDirectory, string currentModPath)
    {
        foreach (var file in Directory.EnumerateFiles(modsDirectory, "nexus-visual*.jar"))
        {
            if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(currentModPath), StringComparison.OrdinalIgnoreCase))
                continue;
            var name = Path.GetFileName(file);
            if (System.Text.RegularExpressions.Regex.IsMatch(
                    name, @"^nexus-visual(?:-\d+(?:\.\d+){1,2})?\.jar$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                File.Delete(file);
        }
    }

    private void FolderButton_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_gameDirectory);
        Process.Start(new ProcessStartInfo { FileName = _gameDirectory, UseShellExecute = true });
    }

    private void ModsFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var modsDirectory = Path.Combine(_gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        Process.Start(new ProcessStartInfo { FileName = modsDirectory, UseShellExecute = true });
    }

    private void SetStatus(string value) => Dispatcher.Invoke(() => StatusText.Text = value);

    private void SetBusy(bool value)
    {
        _busy = value;
        PlayButton.IsEnabled = !value && _licenseValid;
        FolderButton.IsEnabled = !value;
        ModsFolderButton.IsEnabled = !value;
        NicknameBox.IsEnabled = !value;
        RamSlider.IsEnabled = !value;
        PlayButton.Content = value ? "УСТАНОВКА..." : "УСТАНОВИТЬ И PLAY";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        SaveSettings();
        SeasonalAudio.Stop();
    }
}