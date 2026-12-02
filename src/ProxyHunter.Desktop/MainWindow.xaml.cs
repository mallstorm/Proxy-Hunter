using System.IO;
using System.Windows;
using Microsoft.Win32;
using ProxyHunter.Core;

namespace ProxyHunter.Desktop;
public partial class MainWindow : Window
{
    private const int MaxFileBytes = 4 * 1024 * 1024;
    private const int MaxEntries = 20000;
    public MainWindow() => InitializeComponent();
    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var hint = (ProxyProtocol)ProtocolHint.SelectedIndex;
            var (items, invalid, duplicates) = await Task.Run(() => ReadFile(dialog.FileName, hint));
            Entries.ItemsSource = items;
            Status.Text = $"Импортировано: {items.Count}; пропущено: {invalid}; дубликатов: {duplicates}. Адреса не проверены и не сохранены.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { MessageBox.Show(this, ex.Message, "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Warning); }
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
