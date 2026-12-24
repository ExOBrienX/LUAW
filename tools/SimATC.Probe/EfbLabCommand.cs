using SimATC.Core.Efb;
using SimATC.Core.Fleet;

/// <summary>
/// Prueba de LUAW dentro del simulador (ADR-233 a 235): sirve la pantalla con datos de demostración para la app de la EFB y la
/// ventana de la barra, y con --install/--remove pone o quita el paquete de la EFB en Community. Con LUAW cerrado (usa sus
/// mismos puertos). Ctrl+C para salir.
/// </summary>
internal static class EfbLabCommand
{
    public static async Task<int> RunAsync(bool install, bool remove, bool log)
    {
        if (install || remove)
        {
            if (MsfsInstall.FindCommunityFolders() is not [var community, ..])
            {
                Console.WriteLine("No encontré la carpeta Community de MSFS 2024.");
                return 1;
            }
            try
            {
                if (remove)
                {
                    Console.WriteLine(EfbPackage.Remove(community) ? $"App de la EFB quitada de {community}." : "La app de la EFB no estaba instalada.");
                    return 0;
                }
                Console.WriteLine($"App de la EFB instalada en {EfbPackage.Install(Path.Combine("data", "msfs", EfbPackage.FolderName), community)}");
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"No se pudo: {ex.Message}");
                return 1;
            }
        }

        Console.WriteLine("Abre un vuelo y entra en LUAW desde la EFB o desde la barra del simulador. Ctrl+C para salir.");
        if (log)
            _ = Task.Run(SimPanelLog.RunAsync);
        return await RemoteDemoCommand.RunAsync(SimATC.Core.Remote.RemoteProtocol.DefaultPort);
    }
}
