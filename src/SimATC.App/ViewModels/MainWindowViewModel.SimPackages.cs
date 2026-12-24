using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SimATC.Core.Efb;
using SimATC.Core.Fleet;
using SimATC.Core.Text;

namespace SimATC.App.ViewModels;

/// <summary>Un paquete de LUAW para el simulador en Configuración: cómo está y qué se puede hacer con él.</summary>
public sealed partial class SimPackageItem(string folder, string title, string detail) : ObservableObject
{
    public string Folder { get; } = folder;
    public string Title { get; } = title;
    public string Detail { get; } = detail;

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    /// <summary>"Instalar" o "Actualizar".</summary>
    [ObservableProperty]
    public partial string InstallText { get; set; } = "";

    [ObservableProperty]
    public partial bool CanInstall { get; set; }

    [ObservableProperty]
    public partial bool CanRemove { get; set; }
}

/// <summary>
/// Configuración → LUAW dentro del simulador (ADR-236): instala y quita la app de la EFB y la ventana de la barra en Community.
/// Muestran la misma página que el móvil, así que instalar una enciende la segunda pantalla.
/// </summary>
public sealed partial class MainWindowViewModel
{
    public IReadOnlyList<SimPackageItem> SimPackages { get; } =
    [
        new(EfbPackage.FolderName, Tr.T("App para la EFB"), Tr.T("LUAW en la tablet del simulador.")),
        new(EfbPackage.ToolbarFolderName, Tr.T("Ventana en la barra"), Tr.T("Un botón de LUAW en la barra de herramientas, con una ventana que se mueve y se agranda.")),
    ];

    /// <summary>Resultado de la última acción, o null.</summary>
    [ObservableProperty]
    public partial string? SimPackagesMessage { get; private set; }

    /// <summary>Se mira al abrir Configuración y después de cada acción (unos pocos archivos pequeños).</summary>
    private void RefreshSimPackages()
    {
        var targets = EfbPackage.Targets(MsfsInstall.FindCommunityFolders());
        foreach (var item in SimPackages)
        {
            var package = Path.Combine(EfbPackage.BundledFolder, item.Folder);
            item.InstallText = Tr.T("Instalar");
            item.CanInstall = item.CanRemove = false;
            if (targets.Count == 0 || !Directory.Exists(package))
            {
                item.Status = targets.Count == 0 ? Tr.T("No se encontró la carpeta Community de MSFS 2024.") : Tr.T("Esta copia de LUAW no trae el paquete.");
                continue;
            }
            try
            {
                var states = targets.Select(t => EfbPackage.State(package, t, item.Folder)).ToList();
                item.CanRemove = states.Exists(s => s != EfbPackageState.NotInstalled);
                item.CanInstall = states.Exists(s => s != EfbPackageState.Current);
                if (states.Contains(EfbPackageState.Outdated))
                    (item.Status, item.InstallText) = (Tr.T("Instalada, pero hay una versión nueva."), Tr.T("Actualizar"));
                else
                    item.Status = item.CanRemove ? Tr.T("Instalada.") : Tr.T("Sin instalar.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                item.Status = Tr.F("No se pudo revisar: {0}", ex.Message);
            }
        }
    }

    [RelayCommand]
    private void InstallSimPackage(SimPackageItem item) => ChangeSimPackage(item, target =>
    {
        var package = Path.Combine(EfbPackage.BundledFolder, item.Folder);
        if (EfbPackage.State(package, target, item.Folder) != EfbPackageState.Current)
            Log(Tr.F("Paquete instalado en el simulador: {0}", EfbPackage.Install(package, target, item.Folder)));
    }, () =>
    {
        if (!RemoteScreen)
            RemoteScreen = true;
        return Tr.F("{0}: lista. MSFS la carga al iniciarse: si está abierto, la verás la próxima vez.", item.Title);
    });

    [RelayCommand]
    private void RemoveSimPackage(SimPackageItem item) => ChangeSimPackage(item, target =>
    {
        if (EfbPackage.Remove(target, item.Folder))
            Log(Tr.F("Paquete quitado del simulador: {0}", Path.Combine(target, item.Folder)));
    }, () => Tr.F("{0}: quitada. Si MSFS está abierto, desaparece al cerrarlo.", item.Title));

    private void ChangeSimPackage(SimPackageItem item, Action<string> change, Func<string> done)
    {
        try
        {
            foreach (var target in EfbPackage.Targets(MsfsInstall.FindCommunityFolders()))
                change(target);
            SimPackagesMessage = done();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(Tr.F("{0}: no se pudo cambiar ({1}).", item.Title, ex.Message));
            SimPackagesMessage = Tr.F("{0}: MSFS tiene abiertos sus archivos. Inténtalo con el simulador cerrado.", item.Title);
        }
        catch (InvalidOperationException ex)
        {
            SimPackagesMessage = ex.Message;
        }
        RefreshSimPackages();
    }
}
