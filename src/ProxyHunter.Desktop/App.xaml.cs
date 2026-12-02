using System.IO;
using System.Windows;
using ProxyHunter.Infrastructure;
namespace ProxyHunter.Desktop;
public partial class App : Application
{
    private ProfileLease? _profile;
    public static string ProfileDirectory { get; private set; } = "";
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            ProfileDirectory = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.marker"))
                ? Path.Combine(AppContext.BaseDirectory, "data")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mallstorm", "ProxyHunter");
            _profile = new ProfileLease(ProfileDirectory);
            base.OnStartup(e);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Профиль занят другим экземпляром или недоступен для записи.\n" + ex.Message, "Proxy Hunter", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e) { _profile?.Dispose(); base.OnExit(e); }
}
