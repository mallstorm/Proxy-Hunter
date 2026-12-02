using System.IO;
using ProxyHunter.Engine;
using System.Net.Http;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using ProxyHunter.Core;
using ProxyHunter.Infrastructure;
using Microsoft.Data.Sqlite;

namespace ProxyHunter.Desktop;
public partial class MainWindow : Window
{
    private const int MaxFileBytes = 4 * 1024 * 1024;
    private const int MaxEntries = 20000;
    private const int PageSize = 200;
    private EndpointCatalog? _catalog;
    private long _lastId;
    public MainWindow() => InitializeComponent();
    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = App.ProfileDirectory;
            Directory.CreateDirectory(path);
            _catalog = new EndpointCatalog(Path.Combine(path, "catalog.db"));
            await Task.Run(() => _catalog.InitializeAsync());
            ImportButton.IsEnabled = true; FirstButton.IsEnabled = true; AddSourceButton.IsEnabled = true; RemoteImportButton.IsEnabled = true; SaveRemoteButton.IsEnabled = true;
            await ReloadSourcesAsync();
            await ReloadRemoteSourcesAsync();
            await ShowPageAsync(0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or InvalidOperationException)
        { Status.Text = "Каталог недоступен: " + ex.Message; }
    }
    private async void CheckSelected_Click(object sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is not CatalogEntry entry) { Status.Text = "Выберите адрес в каталоге."; return; }
        if (!Uri.TryCreate(TargetUrl.Text, UriKind.Absolute, out var url)) { Status.Text = "Укажите Test Target."; return; }
        CheckButton.IsEnabled = false;
        try
        {
            var target = new TestTarget(url, TargetBody.Text);
            var checker = new ProxyChecker();
            if (!await checker.IsTargetHealthyAsync(target)) { Status.Text = "Test Target недоступен или ответ отличается; результат Inconclusive."; return; }
            var result = await checker.CheckAsync(entry.Endpoint, [target]);
            Status.Text = $"{entry.Address}: {result.Status}; {result.LatencyMs:F0} мс; рейтинг: {result.Score}; анонимность: {result.Anonymity}.";
        }
        catch (ArgumentException ex) { Status.Text = ex.Message; }
        finally { CheckButton.IsEnabled = true; }
    }
    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true || _catalog is null) return;
        ImportButton.IsEnabled = false; FirstButton.IsEnabled = false; NextButton.IsEnabled = false;
        try
        {
            var hint = (ProxyProtocol)ProtocolHint.SelectedIndex;
            var (items, invalid, duplicates) = await Task.Run(() => ReadFile(dialog.FileName, hint));
            var (inserted, existing) = await Task.Run(() => _catalog.UpsertAsync(items));
            await ShowPageAsync(0);
            Status.Text = $"Добавлено: {inserted}; уже в каталоге: {existing}; дубликатов в файле: {duplicates}; пропущено: {invalid}. Адреса не проверены.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or SqliteException)
        { MessageBox.Show(this, ex.Message, "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { ImportButton.IsEnabled = true; FirstButton.IsEnabled = true; }
    }
    private async void RemoteImport_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null) return;
        var url = RemoteUrl.Text;
        var hint = (ProxyProtocol)ProtocolHint.SelectedIndex;
        var selected = RemoteSources.SelectedItem as RemoteSource;
        var tracked = selected is not null && selected.Url == url && selected.Protocol == hint ? selected.Id : (Guid?)null;
        var attemptedAt = DateTimeOffset.UtcNow;
        RemoteImportButton.IsEnabled = false; ImportButton.IsEnabled = false; AddSourceButton.IsEnabled = false;
        try
        {
            using var source = new RemoteTextSource();
            var result = await source.FetchAsync(url, hint);
            var (inserted, existing) = await Task.Run(() => _catalog.UpsertAsync(result.Entries));
            if (tracked is { } id) await Task.Run(() => _catalog.RecordRemoteResultAsync(id, attemptedAt, result.Entries.Count, inserted, null));
            await ShowPageAsync(0);
            Status.Text = $"Добавлено: {inserted}; уже в каталоге: {existing}; дубликатов: {result.Duplicates}; пропущено: {result.Invalid}. Адреса не проверены.";
        }
        catch (Exception ex) when (ex is HttpRequestException or ArgumentException or IOException or InvalidDataException or DecoderFallbackException or TaskCanceledException or SqliteException)
        {
            if (tracked is { } id)
            {
                var code = ex switch { TaskCanceledException => "timeout", SqliteException => "storage", HttpRequestException => "network", _ => "invalid-data" };
                try { await Task.Run(() => _catalog.RecordRemoteResultAsync(id, attemptedAt, null, null, code)); }
                catch (SqliteException) { Status.Text = "Не удалось сохранить состояние источника."; }
            }
            MessageBox.Show(this, ex.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { RemoteImportButton.IsEnabled = true; ImportButton.IsEnabled = true; AddSourceButton.IsEnabled = true; }
    }
    private async Task ReloadRemoteSourcesAsync()
    {
        if (_catalog is null) return;
        RemoteSources.ItemsSource = await Task.Run(() => _catalog.ReadRemoteSourcesAsync());
        RemoteSources.SelectedIndex = -1;
    }
    private async void RemoteSources_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (RemoteSources.SelectedItem is RemoteSource source)
        {
            RemoteUrl.Text = source.Url;
            ProtocolHint.SelectedIndex = (int)source.Protocol;
            DeleteRemoteButton.IsEnabled = true;
            if (_catalog is null) return;
            try
            {
                var result = await Task.Run(() => _catalog.ReadRemoteResultAsync(source.Id));
                if (RemoteSources.SelectedItem is not RemoteSource current || current.Id != source.Id || result is null) return;
                Status.Text = result.LastAttemptAt is null ? "Источник ещё не загружался." :
                    $"Последняя попытка: {result.LastAttemptAt.Value.ToLocalTime():g}; успех: {result.LastSuccessAt?.ToLocalTime().ToString("g") ?? "нет"}; валидных: {result.ValidCount?.ToString() ?? "—"}; ошибка: {result.ErrorCode ?? "нет"}.";
            }
            catch (SqliteException) { Status.Text = "Не удалось прочитать состояние источника."; }
        }
        else DeleteRemoteButton.IsEnabled = false;
    }
    private async void SaveRemote_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null) return;
        try
        {
            var source = new RemoteSource(Guid.NewGuid(), RemoteUrl.Text, (ProxyProtocol)ProtocolHint.SelectedIndex);
            await Task.Run(() => _catalog.SaveRemoteSourceAsync(source));
            await ReloadRemoteSourcesAsync();
            RemoteSources.SelectedItem = RemoteSources.Items.Cast<RemoteSource>().FirstOrDefault(x => x.Id == source.Id);
            Status.Text = "Сетевой источник сохранён. Для загрузки нажмите «Загрузить».";
        }
        catch (Exception ex) when (ex is SqliteException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, ex.Message, "Ошибка источника", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async void DeleteRemote_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null || RemoteSources.SelectedItem is not RemoteSource source) return;
        try
        {
            await Task.Run(() => _catalog.DeleteRemoteSourceAsync(source.Id));
            await ReloadRemoteSourcesAsync();
            Status.Text = "Источник удалён из списка; импортированные адреса сохранены.";
        }
        catch (SqliteException ex) { MessageBox.Show(this, ex.Message, "Ошибка источника", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async Task ReloadSourcesAsync()
    {
        if (_catalog is null) return;
        Sources.ItemsSource = await Task.Run(() => _catalog.ReadSourcesAsync());
        Sources.SelectedIndex = Sources.Items.Count > 0 ? 0 : -1;
    }
    private void Sources_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RefreshSourceButton.IsEnabled = Sources.SelectedItem is LocalSource;
        DeleteSourceButton.IsEnabled = Sources.SelectedItem is LocalSource;
    }
    private async void AddSource_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null) return;
        var dialog = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        var source = new LocalSource(Guid.NewGuid(), Path.GetFileName(dialog.FileName), dialog.FileName, (ProxyProtocol)ProtocolHint.SelectedIndex, true);
        try
        {
            await Task.Run(() => _catalog.SaveSourceAsync(source));
            await ReloadSourcesAsync();
            Sources.SelectedItem = Sources.Items.Cast<LocalSource>().FirstOrDefault(x => x.Id == source.Id);
            Status.Text = "Источник добавлен. Нажмите «Обновить» для импорта.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, ex.Message, "Ошибка источника", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async void RefreshSource_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null || Sources.SelectedItem is not LocalSource source) return;
        RefreshSourceButton.IsEnabled = false; AddSourceButton.IsEnabled = false; DeleteSourceButton.IsEnabled = false; ImportButton.IsEnabled = false;
        try
        {
            var (items, invalid, duplicates) = await Task.Run(() => ReadFile(source.Path, source.Protocol));
            var (inserted, existing) = await Task.Run(() => _catalog.UpsertAsync(items));
            await ShowPageAsync(0);
            Status.Text = $"Источник: {source.Name}. Добавлено: {inserted}; уже в каталоге: {existing}; дубликатов: {duplicates}; пропущено: {invalid}. Адреса не проверены.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or SqliteException)
        { MessageBox.Show(this, ex.Message, "Ошибка источника", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { AddSourceButton.IsEnabled = true; ImportButton.IsEnabled = true; RefreshSourceButton.IsEnabled = Sources.SelectedItem is LocalSource; DeleteSourceButton.IsEnabled = Sources.SelectedItem is LocalSource; }
    }
    private async void DeleteSource_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null || Sources.SelectedItem is not LocalSource source) return;
        try
        {
            await Task.Run(() => _catalog.DeleteSourceAsync(source.Id));
            await ReloadSourcesAsync();
            Status.Text = "Источник удалён из списка; файл и импортированные адреса сохранены.";
        }
        catch (SqliteException ex) { MessageBox.Show(this, ex.Message, "Ошибка источника", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async void First_Click(object sender, RoutedEventArgs e) => await ShowPageAsync(0);
    private async void Next_Click(object sender, RoutedEventArgs e) => await ShowPageAsync(_lastId);
    private async Task ShowPageAsync(long after)
    {
        if (_catalog is null) return;
        FirstButton.IsEnabled = false; NextButton.IsEnabled = false;
        try
        {
            var page = await Task.Run(() => _catalog.ReadPageAsync(after, PageSize));
            Entries.ItemsSource = page;
            if (page.Count > 0) _lastId = page[^1].Id;
            NextButton.IsEnabled = page.Count == PageSize;
            Status.Text = $"На странице: {page.Count}. Адреса не проверены.";
        }
        catch (SqliteException ex) { Status.Text = "Ошибка чтения каталога: " + ex.Message; }
        finally { FirstButton.IsEnabled = true; }
    }
    private static (List<Endpoint>, int, int) ReadFile(string path, ProxyProtocol hint)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFileBytes) throw new InvalidDataException("Файл превышает 4 МиБ.");
        using var reader = new StreamReader(stream);
        var items = new List<Endpoint>(); var seen = new HashSet<string>(StringComparer.Ordinal); int invalid = 0, duplicates = 0;
        while (reader.ReadLine() is { } line)
        {
            if (!EndpointParser.TryParse(line, hint, out var endpoint)) { invalid++; continue; }
            if (!seen.Add(endpoint!.CanonicalId)) { duplicates++; continue; }
            if (items.Count == MaxEntries) throw new InvalidDataException("Более 20 000 уникальных адресов.");
            items.Add(endpoint);
        }
        return (items, invalid, duplicates);
    }
}
