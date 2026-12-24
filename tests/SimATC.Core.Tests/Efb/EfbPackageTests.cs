using System.Text.Json;

using SimATC.Core.Efb;

namespace SimATC.Core.Tests.Efb;

/// <summary>ADR-233: instalar y quitar la app de la EFB solo toca la carpeta de LUAW.</summary>
public sealed class EfbPackageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "luaw-efb-" + Guid.NewGuid().ToString("N"));

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;

    private string Package(string version)
    {
        var p = Folder("paquete");
        File.WriteAllText(Path.Combine(p, "manifest.json"), $$"""{"creator":"LUAW","package_version":"{{version}}"}""");
        Directory.CreateDirectory(Path.Combine(p, "html_ui", "a"));
        File.WriteAllText(Path.Combine(p, "html_ui", "a", version + ".js"), "x");
        return p;
    }

    [Fact]
    public void Installs_updates_and_removes_only_its_own_folder()
    {
        var community = Folder("Community");
        var other = Directory.CreateDirectory(Path.Combine(community, "otro-addon")).FullName;
        Assert.Null(EfbPackage.InstalledVersion(community));
        Assert.False(EfbPackage.Remove(community));

        EfbPackage.Install(Package("1.0"), community);
        Assert.Equal("1.0", EfbPackage.InstalledVersion(community));
        Directory.Delete(Path.Combine(_dir, "paquete"), true);
        var target = EfbPackage.Install(Package("1.1"), community);
        Assert.Equal("1.1", EfbPackage.InstalledVersion(community));
        Assert.Equal(["1.1.js"], Directory.GetFiles(Path.Combine(target, "html_ui", "a")).Select(Path.GetFileName)); // sin restos de la 1.0

        Assert.True(EfbPackage.Remove(community));
        Assert.False(Directory.Exists(target));
        Assert.True(Directory.Exists(other));
    }

    [Fact]
    public void The_layout_lists_the_real_size_of_each_file()
    {
        var target = EfbPackage.Install(Package("1.0"), Folder("Community"));
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(target, "layout.json")));
        var only = Assert.Single(doc.RootElement.GetProperty("content").EnumerateArray()); // sin manifest.json ni layout.json
        Assert.Equal("html_ui/a/1.0.js", only.GetProperty("path").GetString());
        Assert.Equal(1, only.GetProperty("size").GetInt64());
        Assert.True(only.GetProperty("date").GetInt64() > 0);
    }

    [Fact]
    public void Knows_if_what_is_installed_is_the_one_luaw_carries()
    {
        var community = Folder("Community");
        var package = Package("1.0");
        Assert.Equal(EfbPackageState.NotInstalled, EfbPackage.State(package, community));
        EfbPackage.Install(package, community);
        Assert.Equal(EfbPackageState.Current, EfbPackage.State(package, community));
        Assert.Equal(EfbPackageState.NotInstalled, EfbPackage.State(package, community, EfbPackage.ToolbarFolderName));
        // Misma versión pero otro contenido (una copia de prueba): también hay que actualizar.
        File.WriteAllText(Path.Combine(community, EfbPackage.FolderName, "html_ui", "a", "1.0.js"), "y");
        Assert.Equal(EfbPackageState.Outdated, EfbPackage.State(package, community));
    }

    [Fact]
    public void If_the_simulator_has_a_file_open_nothing_is_lost()
    {
        var community = Folder("Community");
        var target = EfbPackage.Install(Package("1.0"), community);
        using (File.Open(Path.Combine(target, "html_ui", "a", "1.0.js"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => EfbPackage.Remove(community));
        Assert.Equal(EfbPackageState.Current, EfbPackage.State(Path.Combine(_dir, "paquete"), community));
        Assert.True(EfbPackage.Remove(community));
        Assert.Empty(Directory.GetDirectories(community));
    }

    [Fact]
    public void One_community_folder_per_simulator()
    {
        Assert.Equal([@"C:\a\Community", @"D:\b\Community2024"],
            EfbPackage.Targets([@"C:\a\Community", @"C:\a\Community2024", @"D:\b\Community2024"]));
        Assert.Throws<ArgumentException>(() => EfbPackage.Remove(_dir, "otro-addon"));
    }

    /// <summary>data/msfs lo arma build.mjs: si se toca el código y no se vuelve a armar, LUAW instalaría lo viejo.</summary>
    [Fact]
    public void The_bundled_packages_match_the_sources()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "SimATC.slnx")))
            root = Path.GetDirectoryName(root)!;
        string Read(params string[] p) => File.ReadAllText(Path.Combine([root, .. p])).ReplaceLineEndings("\n").Trim();
        string[] app = ["tools", "SimATC.EfbApp"], efb = ["data", "msfs", "luaw-efb", "html_ui", "efb_ui", "efb_apps", "LuawApp"],
            bar = ["data", "msfs", "luaw-toolbar", "html_ui", "InGamePanels", "LuawPanel"];
        var host = Read([.. app, "src", "host.js"]);
        Assert.Contains(host, Read([.. efb, "LuawApp.js"]));
        Assert.Contains(Read([.. app, "src", "app.js"]), Read([.. efb, "LuawApp.js"]));
        Assert.Contains(host, Read([.. bar, "LuawPanel.js"]));
        Assert.Contains(Read([.. app, "panel", "panel.js"]), Read([.. bar, "LuawPanel.js"]));
        Assert.Contains(Read([.. app, "panel", "panel.css"]), Read([.. bar, "LuawPanel.html"]));
        Assert.True(File.Exists(Path.Combine(root, "data", "msfs", "luaw-toolbar", "InGamePanels", "luaw-toolbar.spb")));
        foreach (var name in new[] { EfbPackage.FolderName, EfbPackage.ToolbarFolderName })
        {
            var source = Path.Combine(root, "data", "msfs", name);
            var community = Folder("Real");
            EfbPackage.Install(source, community, name);
            Assert.Equal(EfbPackageState.Current, EfbPackage.State(source, community, name));
        }
    }

    [Fact]
    public void A_folder_that_is_not_from_luaw_is_never_deleted()
    {
        var community = Folder("Community");
        var foreign = Directory.CreateDirectory(Path.Combine(community, EfbPackage.FolderName)).FullName;
        File.WriteAllText(Path.Combine(foreign, "manifest.json"), """{"creator":"Otro","package_version":"9"}""");
        Assert.Throws<InvalidOperationException>(() => EfbPackage.Remove(community));
        Assert.Throws<InvalidOperationException>(() => EfbPackage.Install(Package("1.0"), community));
        Assert.True(File.Exists(Path.Combine(foreign, "manifest.json")));
        Assert.Throws<InvalidOperationException>(() => EfbPackage.Install(foreign, Folder("Otra")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
