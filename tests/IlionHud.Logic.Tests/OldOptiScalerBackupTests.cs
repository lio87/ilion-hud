using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// The backup of an OptiScaler that was already in a game. What matters: it saves the loader, the
/// config and the folder, it puts the same bytes back, and a damaged backup writes nothing.
/// </summary>
public class OldOptiScalerBackupTests : IDisposable
{
    private readonly string _game;
    private readonly string _store;

    public OldOptiScalerBackupTests()
    {
        _game = Path.Combine(Path.GetTempPath(), "xax-backup-" + Guid.NewGuid().ToString("N"));
        _store = Path.Combine(_game, "_store");

        Directory.CreateDirectory(Path.Combine(_game, "OptiScaler", "custom"));
        File.WriteAllText(Path.Combine(_game, "dxgi.dll"), "old loader");
        File.WriteAllText(Path.Combine(_game, "OptiScaler.ini"), "Fsr4Model=1");
        File.WriteAllText(Path.Combine(_game, "OptiScaler", "custom", "thing.dll"), "custom");
    }

    [Fact]
    public void A_backup_saves_the_loader_the_ini_and_the_folder()
    {
        var manifest = OldOptiScalerBackup.Create(_game, "Test Game", "dxgi.dll", "1.7.0", _store);

        Assert.NotNull(manifest);
        Assert.Contains(manifest!.Files, f => f.Path == "dxgi.dll");
        Assert.Contains(manifest.Files, f => f.Path == "OptiScaler.ini");
        Assert.Contains(manifest.Files, f => f.Path.EndsWith("thing.dll", StringComparison.Ordinal));
    }

    [Fact]
    public void Restore_puts_the_same_bytes_back()
    {
        var manifest = OldOptiScalerBackup.Create(_game, "Test Game", "dxgi.dll", "1.7.0", _store)!;

        File.WriteAllText(Path.Combine(_game, "dxgi.dll"), "ILION instead");
        File.Delete(Path.Combine(_game, "OptiScaler", "custom", "thing.dll"));

        var restored = OldOptiScalerBackup.Restore(_game, manifest.Id, _store);

        Assert.Contains("dxgi.dll", restored);
        Assert.Equal("old loader", File.ReadAllText(Path.Combine(_game, "dxgi.dll")));
        Assert.True(File.Exists(Path.Combine(_game, "OptiScaler", "custom", "thing.dll")));
    }

    [Fact]
    public void A_damaged_backup_is_refused_and_nothing_is_written()
    {
        var manifest = OldOptiScalerBackup.Create(_game, "Test Game", "dxgi.dll", "1.7.0", _store)!;

        File.WriteAllText(Path.Combine(_game, "dxgi.dll"), "ILION instead");
        File.WriteAllText(Path.Combine(_store, manifest.Id, "files", "dxgi.dll"), "tampered");

        Assert.Throws<IOException>(() => OldOptiScalerBackup.Restore(_game, manifest.Id, _store));
        Assert.Equal("ILION instead", File.ReadAllText(Path.Combine(_game, "dxgi.dll")));
    }

    [Fact]
    public void Backups_are_listed_per_game()
    {
        OldOptiScalerBackup.Create(_game, "Test Game", "dxgi.dll", "1.7.0", _store);
        OldOptiScalerBackup.Create(_game, "Other Game", "dxgi.dll", "1.7.0", _store);

        var listed = OldOptiScalerBackup.List("Test Game", _store);

        Assert.Single(listed);
        Assert.Equal("Test Game", listed[0].Game);
    }

    [Fact]
    public void A_folder_with_no_OptiScaler_saves_nothing()
    {
        var empty = Path.Combine(_game, "empty");
        Directory.CreateDirectory(empty);

        Assert.Null(OldOptiScalerBackup.Create(empty, "Test Game", null, null, _store));
    }

    public void Dispose()
    {
        try { Directory.Delete(_game, true); } catch { }
    }
}
