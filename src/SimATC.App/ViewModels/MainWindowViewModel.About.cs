using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using SimATC.Core.Text;

namespace SimATC.App.ViewModels;

/// <summary>
/// "Acerca de LUAW" en Configuración (ADR-150): versión, licencia, aviso de que no está afiliado a nadie y acceso a
/// los avisos de terceros y al código fuente (la GPL-3.0 pide que el código esté disponible).
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>Repositorio público del proyecto.</summary>
    public const string SourceUrl = "https://github.com/ExOBrienX/LUAW";

    /// <summary>Donación voluntaria (ADR-155): la app es y seguirá siendo gratis, sin funciones de pago.</summary>
    public const string DonateUrl = "https://ko-fi.com/exo_brienx";

    /// <summary>La versión de Directory.Build.props (sin el hash del commit que agrega el SDK).</summary>
    public static string AppVersion { get; } =
        (typeof(MainWindowViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?")
        .Split('+')[0];

    public string AboutTitle => Tr.F("LUAW {0}", AppVersion);

    /// <summary>
    /// Los avisos de terceros: en el paquete están junto a la carpeta de la app (THIRD-PARTY-NOTICES.txt); en desarrollo,
    /// en la raíz del repositorio (.md). Se buscan subiendo desde el ejecutable.
    /// </summary>
    private static string? FindUpwards(params string[] names)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            foreach (var name in names)
            {
                var path = Path.Combine(dir.FullName, name);
                if (File.Exists(path) || Directory.Exists(path))
                    return path;
            }
        }
        return null;
    }

    [RelayCommand]
    private void OpenNotices()
    {
        if (FindUpwards("THIRD-PARTY-NOTICES.txt", "THIRD-PARTY-NOTICES.md") is { } path)
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else
            OpenUrl(SourceUrl + "/blob/main/THIRD-PARTY-NOTICES.md");
    }

    [RelayCommand]
    private void OpenLicenseFolder()
    {
        if (FindUpwards("licenses") is { } dir && Directory.Exists(dir))
            OpenFolder(dir);
        else
            OpenUrl(SourceUrl + "/blob/main/LICENSE");
    }

    [RelayCommand]
    private void OpenSource() => OpenUrl(SourceUrl);

    [RelayCommand]
    private void OpenDonate() => OpenUrl(DonateUrl);

    /// <summary>
    /// "Reportar un problema" (ADR-189): arma el zip de logs (sin el usuario de Windows) y lo muestra en el Explorador, abre el
    /// formulario de Tally con lo que LUAW sabe ya escrito y explica en tres pasos qué hacer. Sin zip (sin permiso para
    /// escribir), igual abre el formulario.
    /// </summary>
    [RelayCommand]
    private void ReportProblem()
    {
        var zip = CreateLogsZip();
        if (zip is not null)
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = true });
        OpenUrl(Core.Diagnostics.ProblemReport.Url(ReportContext()));
        Notice = new NoticeDialog(Tr.T("Reportar un problema"),
            (zip is not null
                ? Tr.F("1. Se guardó el zip de logs en tu escritorio ({0}), sin tu nombre de usuario de Windows, y se abrió su carpeta.", Path.GetFileName(zip))
                : Tr.T("1. No se pudo guardar el zip de logs: búscalos en Diagnóstico → Abrir carpeta de datos → logs."))
            + "\n" + Tr.T("2. En el navegador se abrió el formulario, con tu versión y aeropuerto ya escritos.")
            + "\n" + Tr.T("3. Cuenta qué pasó y arrastra el zip al campo «Logs». Si es una idea, no hace falta."),
            Tr.T("Entendido"));
    }

    /// <summary>Lo que el formulario recibe sin que el usuario lo escriba: nada personal.</summary>
    private Core.Diagnostics.ProblemReport.Context ReportContext()
    {
        string? models = _matcher is { } m
            ? $"FSLTL {m.CountFrom(Core.Fleet.ModelSource.Fsltl)} · AIG {m.CountFrom(Core.Fleet.ModelSource.Aig)}"
            : null;
        return new(AppVersion, Airport?.Icao, _settings.TrafficLevel.ToString(), _settings.Mode.ToString(), _settings.AtcLanguage.ToString(),
            models, Plan?.Destination.Icao);
    }
    private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
