namespace ProxyHunter.Infrastructure;

/// <summary>Exclusive lifetime ownership of a profile, shared across processes.</summary>
public sealed class ProfileLease : IDisposable
{
    private readonly FileStream _lock;
    public string DirectoryPath { get; }
    public ProfileLease(string directory)
    {
        DirectoryPath = Path.GetFullPath(directory);
        Directory.CreateDirectory(DirectoryPath);
        _lock = new FileStream(Path.Combine(DirectoryPath, "profile.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    public void Dispose() => _lock.Dispose();
}
