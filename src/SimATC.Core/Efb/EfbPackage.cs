using System.Text.Json;

using SimATC.Core.Text;

namespace SimATC.Core.Efb;

/// <summary>Cómo está un paquete de LUAW en el simulador.</summary>
public enum EfbPackageState
{
    NotInstalled,
    Current,

    /// <summary>Está, pero no es igual al que trae esta versión de LUAW.</summary>
    Outdated,
}

/// <summary>
/// Los paquetes de LUAW para el simulador: la app de la EFB (ADR-233) y la ventana de la barra (ADR-235). Se copian a la carpeta
/// Community (ADR-236). Solo toca sus dos carpetas, y para borrarlas comprueba antes que sean de LUAW.
/// </summary>
public static class EfbPackage
{
    public const string FolderName = "luaw-efb";
    public const string ToolbarFolderName = "luaw-toolbar";
    private const string Creator = "LUAW";
    private const string Layout = "layout.json";
    private const string Manifest = "manifest.json";

    /// <summary>Los paquetes que trae LUAW, ya armados por <c>tools/SimATC.EfbApp/build.mjs</c>.</summary>
    public static string BundledFolder { get; } = Path.Combine(AppContext.BaseDirectory, "data", "msfs");

    /// <summary>Una carpeta Community por instalación del simulador (cada una puede tener "Community" y "Community2024").</summary>
    public static IReadOnlyList<string> Targets(IReadOnlyList<string> communityFolders) =>
        [.. communityFolders.DistinctBy(f => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(f)), StringComparer.OrdinalIgnoreCase)];

    /// <summary>Versión instalada en esa carpeta Community, o null si no está (o lo que hay no es de LUAW).</summary>
    public static string? InstalledVersion(string community, string name = FolderName) => VersionAt(Target(community, name));

    /// <summary>Compara lo instalado con <paramref name="package"/> archivo por archivo (sin layout.json, que se escribe al instalar).</summary>
    public static EfbPackageState State(string package, string community, string name = FolderName)
    {
        var target = Target(community, name);
        if (VersionAt(target) is null)
            return EfbPackageState.NotInstalled;
        var ours = Files(package);
        return ours.SequenceEqual(Files(target), StringComparer.OrdinalIgnoreCase)
            && ours.All(f => Same(Path.Combine(package, f), Path.Combine(target, f)))
            ? EfbPackageState.Current : EfbPackageState.Outdated;
    }

    /// <summary>Copia el paquete (reemplaza el anterior). Devuelve la carpeta donde quedó.</summary>
    /// <exception cref="InvalidOperationException">El origen no es el paquete de LUAW, o el destino es de otro.</exception>
    /// <exception cref="IOException">El simulador tiene abierto el anterior: queda como estaba.</exception>
    public static string Install(string package, string community, string name = FolderName)
    {
        if (VersionAt(package) is null)
            throw new InvalidOperationException(Tr.F("No es un paquete de LUAW: {0}", package));
        var target = Target(community, name);
        Remove(community, name);
        try
        {
            foreach (var file in Files(package))
            {
                var to = Path.Combine(target, file);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(Path.Combine(package, file), to, overwrite: true);
            }
            WriteLayout(target);
        }
        catch
        {
            // A medias el simulador podría cargar algo roto: mejor nada.
            if (Directory.Exists(target))
                Directory.Delete(target, recursive: true);
            throw;
        }
        return target;
    }

    /// <summary>Quita el paquete. false si no estaba.</summary>
    /// <exception cref="InvalidOperationException">Hay una carpeta con ese nombre que no es de LUAW: no se toca.</exception>
    /// <exception cref="IOException">El simulador lo tiene abierto: queda como estaba.</exception>
    public static bool Remove(string community, string name = FolderName)
    {
        var target = new DirectoryInfo(Target(community, name));
        if (!target.Exists)
            return false;
        // Un enlace (gestor de addons): se quita el enlace, nunca lo que hay detrás.
        if (target.LinkTarget is not null)
        {
            target.Delete();
            return true;
        }
        if (VersionAt(target.FullName) is null)
            throw new InvalidOperationException(Tr.F("La carpeta {0} no es de LUAW: no se toca.", target.FullName));
        // Primero se renombra: si el simulador tiene algún archivo abierto falla aquí, entero, y no se borra a medias.
        var old = target.FullName + ".old-" + Guid.NewGuid().ToString("N")[..8];
        Directory.Move(target.FullName, old);
        Directory.Delete(old, recursive: true);
        return true;
    }

    private static string Target(string community, string name) => name is FolderName or ToolbarFolderName
        ? Path.Combine(community, name)
        : throw new ArgumentException($"Paquete desconocido: {name}", nameof(name));

    /// <summary>Rutas relativas de los archivos del paquete, ordenadas y sin layout.json.</summary>
    private static string[] Files(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f))
            .Where(f => !f.Equals(Layout, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];

    private static bool Same(string a, string b) =>
        new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    /// <summary>
    /// La lista de archivos que lee el simulador (los que no están o no miden lo que dice, no los carga): ruta en minúsculas con "/",
    /// tamaño y fecha en FILETIME, como la que arma el SDK. Sin el manifest ni ella misma.
    /// </summary>
    private static void WriteLayout(string target)
    {
        var content = Files(target).Where(f => !f.Equals(Manifest, StringComparison.OrdinalIgnoreCase)).Select(f =>
        {
            var info = new FileInfo(Path.Combine(target, f));
            return new { path = f.Replace('\\', '/').ToLowerInvariant(), size = info.Length, date = info.LastWriteTimeUtc.ToFileTimeUtc() };
        });
        File.WriteAllBytes(Path.Combine(target, Layout), JsonSerializer.SerializeToUtf8Bytes(new { content }, LayoutJson));
    }

    private static readonly JsonSerializerOptions LayoutJson = new() { WriteIndented = true };

    private static string? VersionAt(string folder)
    {
        var manifest = Path.Combine(folder, Manifest);
        if (!File.Exists(manifest))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
            return doc.RootElement.TryGetProperty("creator", out var c) && c.GetString() == Creator
                && doc.RootElement.TryGetProperty("package_version", out var v) ? v.GetString() : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
