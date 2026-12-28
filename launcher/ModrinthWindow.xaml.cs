using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace NexusLauncher;

public enum ModrinthContentType
{
    Mods,
    ResourcePacks
}

public sealed class InstalledEntry
{
    public string Name { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string SizeLabel { get; init; } = "";
}

public sealed class ModrinthProject
{
    public string ProjectId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public long Downloads { get; init; }
    public string DownloadsLabel => $"{Downloads:N0} downloads";
}

public partial class ModrinthWindow : UserControl
{
    private const string GameVersion = "1.21.11";
    private static readonly HttpClient Http = CreateHttpClient();
    private readonly string _instanceDirectory;
    private readonly ModrinthContentType _contentType;
    private readonly ObservableCollection<ModrinthProject> _projects = new();
    private readonly ObservableCollection<InstalledEntry> _installed = new();
    private bool _busy;

    public ModrinthWindow(string instanceDirectory, ModrinthContentType contentType)
    {
        InitializeComponent();
        _instanceDirectory = instanceDirectory;
        _contentType = contentType;
        ResultsList.ItemsSource = _projects;
        InstalledList.ItemsSource = _installed;
        CategoryBox.SelectedIndex = 0;
        Loaded += (_, _) => RefreshInstalled();

        if (contentType == ModrinthContentType.Mods)
        {
            HeaderTitle.Text = "MODRINTH MODS";
            HeaderSubtitle.Text = "Minecraft 1.21.11 · Fabric · устанавливается в отдельный профиль NEXUS";
            ImportButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            HeaderTitle.Text = "RESOURCE PACKS";
            HeaderSubtitle.Text = "Ресурспаки для Minecraft Java 1.21.11 · только профиль NEXUS";
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NEXUS-Launcher/0.1.0 (github.com/truskovv164-star/nexus-client)");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    private async void SearchButton_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SearchAsync();
        }
    }

    private async Task SearchAsync()
    {
        if (_busy) return;
        var query = SearchBox.Text.Trim();
        SetBusy(true, "Ищем проекты на Modrinth...");
        _projects.Clear();
        try
        {
            var projectType = _contentType == ModrinthContentType.Mods ? "mod" : "resourcepack";
            var facetList = _contentType == ModrinthContentType.Mods
                ? new List<string[]> { new[] { "project_type:mod" }, new[] { "versions:" + GameVersion }, new[] { "categories:fabric" } }
                : new List<string[]> { new[] { "project_type:resourcepack" }, new[] { "versions:" + GameVersion } };
            if (_contentType == ModrinthContentType.Mods &&
                CategoryBox.SelectedItem is ComboBoxItem categoryItem &&
                !string.IsNullOrWhiteSpace(categoryItem.Tag?.ToString()))
                facetList.Add(new[] { "categories:" + categoryItem.Tag });
            var facetJson = Uri.EscapeDataString(JsonSerializer.Serialize(facetList));
            var queryPart = string.IsNullOrWhiteSpace(query) ? "" : "query=" + Uri.EscapeDataString(query) + "&";
            var url = $"https://api.modrinth.com/v2/search?{queryPart}facets={facetJson}&limit=50&index=relevance";
            using var response = await Http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

            foreach (var hit in document.RootElement.GetProperty("hits").EnumerateArray())
            {
                _projects.Add(new ModrinthProject
                {
                    ProjectId = hit.GetProperty("project_id").GetString() ?? "",
                    Title = hit.GetProperty("title").GetString() ?? "Unknown project",
                    Description = hit.TryGetProperty("description", out var description) ? description.GetString() ?? "" : "",
                    Downloads = hit.TryGetProperty("downloads", out var downloads) ? downloads.GetInt64() : 0
                });
            }

            SetStatus(_projects.Count == 0
                ? $"Ничего не найдено для Minecraft {GameVersion}."
                : $"Найдено: {_projects.Count}. Выбери проект и нажми «УСТАНОВИТЬ В NEXUS».");
        }
        catch (Exception ex)
        {
            SetStatus("Ошибка поиска: " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || ResultsList.SelectedItem is not ModrinthProject project) return;
        SetBusy(true, "Проверяем совместимую версию...");
        try
        {
            Directory.CreateDirectory(TargetDirectory);
            var version = await GetCompatibleVersionAsync(project.ProjectId);
            if (version is null)
                throw new InvalidDataException("Для этого проекта не найдена версия, совместимая с Minecraft 1.21.11" +
                    (_contentType == ModrinthContentType.Mods ? " и Fabric." : "."));

            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await InstallVersionAsync(version.Value, installed);
            RefreshInstalled();
            SetStatus($"Установлено: {project.Title}. Файлы находятся в {TargetDirectory}");
            MessageBox.Show($"«{project.Title}» установлен в отдельный профиль NEXUS.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось установить проект: " + ex.Message);
            MessageBox.Show(ex.Message, "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private string TargetDirectory => Path.Combine(_instanceDirectory,
        _contentType == ModrinthContentType.Mods ? "mods" : "resourcepacks");

    private async Task<JsonElement?> GetCompatibleVersionAsync(string projectId)
    {
        var loaders = _contentType == ModrinthContentType.Mods ? new[] { "fabric" } : new[] { "minecraft" };
        var url = $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}/version" +
                  $"?loaders={Uri.EscapeDataString(JsonSerializer.Serialize(loaders))}" +
                  $"&game_versions={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { GameVersion }))}";
        using var response = await Http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var versions = document.RootElement;
        if (versions.GetArrayLength() == 0) return null;
        return versions[0].Clone();
    }

    private async Task InstallVersionAsync(JsonElement version, HashSet<string> installed)
    {
        var versionId = version.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
        if (!string.IsNullOrWhiteSpace(versionId) && !installed.Add(versionId)) return;

        if (!version.TryGetProperty("files", out var files) || files.GetArrayLength() == 0)
            throw new InvalidDataException("У выбранной версии нет файлов для скачивания.");

        var selectedFile = files.EnumerateArray().FirstOrDefault(f =>
            f.TryGetProperty("primary", out var primary) && primary.GetBoolean());
        if (selectedFile.ValueKind == JsonValueKind.Undefined) selectedFile = files[0];

        var fileName = selectedFile.GetProperty("filename").GetString() ?? "download";
        var downloadUrl = selectedFile.GetProperty("url").GetString()
            ?? throw new InvalidDataException("Modrinth не вернул ссылку на файл.");

        if (_contentType == ModrinthContentType.Mods &&
            !fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Modrinth вернул файл, который не является JAR-модом.");

        var destinationName = Path.GetFileName(fileName);
        if (_contentType == ModrinthContentType.ResourcePacks &&
            destinationName.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))
            destinationName = Path.ChangeExtension(destinationName, ".zip");

        SetStatus("Скачиваем " + fileName + "...");
        var destination = Path.Combine(TargetDirectory, destinationName);
        await DownloadVerifiedAsync(downloadUrl, destination, selectedFile);

        if (_contentType == ModrinthContentType.ResourcePacks)
        {
            try
            {
                using var packArchive = ZipFile.OpenRead(destination);
                if (!packArchive.Entries.Any(entry =>
                    string.Equals(entry.FullName, "pack.mcmeta", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Этот файл не является Java resource pack: отсутствует pack.mcmeta.");
            }
            catch
            {
                if (File.Exists(destination)) File.Delete(destination);
                throw;
            }
        }

        if (_contentType != ModrinthContentType.Mods ||
            !version.TryGetProperty("dependencies", out var dependencies))
            return;

        foreach (var dependency in dependencies.EnumerateArray())
        {
            var type = dependency.TryGetProperty("dependency_type", out var typeElement)
                ? typeElement.GetString() : null;
            if (!string.Equals(type, "required", StringComparison.OrdinalIgnoreCase)) continue;

            JsonElement? dependencyVersion = null;
            if (dependency.TryGetProperty("version_id", out var dependencyVersionId) &&
                dependencyVersionId.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(dependencyVersionId.GetString()))
            {
                using var depResponse = await Http.GetAsync("https://api.modrinth.com/v2/version/" +
                    Uri.EscapeDataString(dependencyVersionId.GetString()!));
                depResponse.EnsureSuccessStatusCode();
                using var depDocument = JsonDocument.Parse(await depResponse.Content.ReadAsStringAsync());
                dependencyVersion = depDocument.RootElement.Clone();
            }
            else if (dependency.TryGetProperty("project_id", out var projectIdElement) &&
                     projectIdElement.ValueKind == JsonValueKind.String)
            {
                dependencyVersion = await GetCompatibleModVersionAsync(projectIdElement.GetString()!);
            }

            if (dependencyVersion.HasValue)
                await InstallVersionAsync(dependencyVersion.Value, installed);
        }
    }

    private async Task<JsonElement?> GetCompatibleModVersionAsync(string projectId)
    {
        var url = $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}/version" +
                  $"?loaders={Uri.EscapeDataString("[\"fabric\"]")}" +
                  $"&game_versions={Uri.EscapeDataString("[\"1.21.11\"]")}";
        using var response = await Http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetArrayLength() == 0 ? null : document.RootElement[0].Clone();
    }

    private static async Task DownloadVerifiedAsync(string url, string destination, JsonElement file)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var temporary = destination + ".download";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync())
            await using (var output = File.Create(temporary))
                await input.CopyToAsync(output);

            if (file.TryGetProperty("hashes", out var hashes) &&
                hashes.TryGetProperty("sha512", out var sha512Element))
            {
                var expected = sha512Element.GetString();
                if (!string.IsNullOrWhiteSpace(expected))
                {
                    await using var stream = File.OpenRead(temporary);
                    var actual = Convert.ToHexString(await SHA512.HashDataAsync(stream)).ToLowerInvariant();
                    if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Контрольная сумма файла не совпала. Скачивание отменено.");
                }
            }

            File.Move(temporary, destination, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Импорт Java resource pack",
            Filter = "Resource packs (*.zip;*.mcpack)|*.zip;*.mcpack",
            Multiselect = true
        };
        if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;

        Directory.CreateDirectory(TargetDirectory);
        var imported = 0;
        var rejected = new List<string>();
        foreach (var source in dialog.FileNames)
        {
            try
            {
                using var archive = ZipFile.OpenRead(source);
                if (!archive.Entries.Any(entry =>
                    string.Equals(entry.FullName, "pack.mcmeta", StringComparison.OrdinalIgnoreCase)))
                {
                    rejected.Add(Path.GetFileName(source) + " — это не Java resource pack (нет pack.mcmeta).");
                    continue;
                }

                var baseName = Path.GetFileNameWithoutExtension(source);
                var safeName = string.Concat(baseName.Select(c =>
                    Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                var destination = Path.Combine(TargetDirectory, safeName + ".zip");
                File.Copy(source, destination, true);
                imported++;
            }
            catch (Exception ex)
            {
                rejected.Add(Path.GetFileName(source) + " — " + ex.Message);
            }
        }

        var message = $"Импортировано: {imported}.";
        if (rejected.Count > 0)
            message += "\n\nНе импортировано:\n" + string.Join("\n", rejected);
        message += "\n\nВажно: обычные Bedrock .mcpack-паки несовместимы с Minecraft Java. Поддерживаются только .mcpack-архивы, внутри которых есть pack.mcmeta.";
        SetStatus(message);
        RefreshInstalled();
        MessageBox.Show(message, "NEXUS LAUNCHER", MessageBoxButton.OK,
            rejected.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void SetStatus(string message) => Dispatcher.Invoke(() => StatusText.Text = message);

    private void SetBusy(bool busy, string? message = null)
    {
        _busy = busy;
        SearchButtonEnabled(!busy);
        InstallButton.IsEnabled = !busy && ResultsList.SelectedItem is ModrinthProject;
        ImportButton.IsEnabled = !busy;
        RemoveButton.IsEnabled = !busy && InstalledList.SelectedItem is InstalledEntry;
        if (message is not null) SetStatus(message);
    }

    private void SearchButtonEnabled(bool enabled)
    {
        SearchButton.IsEnabled = enabled;
        SearchBox.IsEnabled = enabled;
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        InstallButton.IsEnabled = !_busy && ResultsList.SelectedItem is ModrinthProject;
    }

    private async void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && _contentType == ModrinthContentType.Mods)
            await SearchAsync();
    }

    private void RefreshInstalled_Click(object sender, RoutedEventArgs e) => RefreshInstalled();

    private void RefreshInstalled()
    {
        if (InstalledList is null) return;
        Directory.CreateDirectory(TargetDirectory);
        _installed.Clear();
        foreach (var file in Directory.EnumerateFiles(TargetDirectory)
                     .Where(path => _contentType == ModrinthContentType.Mods
                         ? path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
                         : path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
        {
            var info = new FileInfo(file);
            _installed.Add(new InstalledEntry
            {
                Name = info.Name,
                FullPath = info.FullName,
                SizeLabel = $"{Math.Max(1, info.Length / 1024)} KB"
            });
        }
        InstalledCountText.Text = $"{_installed.Count} файлов";
        RemoveButton.IsEnabled = !_busy && InstalledList.SelectedItem is InstalledEntry;
    }

    private void InstalledList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RemoveButton.IsEnabled = !_busy && InstalledList.SelectedItem is InstalledEntry;
    }

    private void RemoveInstalled_Click(object sender, RoutedEventArgs e)
    {
        if (InstalledList.SelectedItem is not InstalledEntry item) return;
        var answer = MessageBox.Show(
            $"Удалить файл «{item.Name}» из профиля NEXUS?",
            "NEXUS LAUNCHER", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            if (File.Exists(item.FullPath)) File.Delete(item.FullPath);
            RefreshInstalled();
            SetStatus($"Удалён файл: {item.Name}");
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось удалить файл: " + ex.Message);
        }
    }
}