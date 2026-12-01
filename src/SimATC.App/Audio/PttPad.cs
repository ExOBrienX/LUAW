using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SimATC.App.Audio;

/// <summary>
/// El botón del mando para hablar (V-16, ADR-198): joystick, HOTAS, volante o mando de consola. Se lee con la API de
/// joysticks de Windows (winmm: <c>joyGetPosEx</c> y <c>joyGetDevCapsW</c>, verificadas en Microsoft Learn y en
/// joystickapi.h/mmsyscom.h del SDK 10.0.26100): funciona aunque la ventana activa sea el simulador y solo lee, no le quita
/// el botón a nadie. El mando se guarda por fabricante y producto ("VID_054C&amp;PID_0CE6"), que no cambian al desconectarlo
/// (el número de Windows sí); el nombre que se muestra es el que Windows guarda para ese mando ("DualSense Wireless
/// Controller") o, si no lo tiene, el del driver. En otros sistemas, nunca hay mandos.
/// </summary>
public static class PttPad
{
    /// <summary>Un mando conectado: número de Windows (0 a 15), clave (fabricante y producto) y nombre.</summary>
    public readonly record struct Pad(int Id, string Key, string Name);

    private const int MaxPads = 16;
    private const uint JoyReturnButtons = 0x80; // JOY_RETURNBUTTONS
    private const uint JoyReturnPov = 0x40; // JOY_RETURNPOV
    private const uint PovCentered = 0xFFFF; // JOY_POVCENTERED, (WORD) -1

    /// <summary>
    /// Botones 1 a 32 y, de 33 a 36, la cruceta (POV hat: arriba, derecha, abajo, izquierda). Windows no la da como
    /// botones sino como un ángulo en centésimas de grado; una diagonal cuenta para las dos direcciones.
    /// </summary>
    public const int MaxButton = 36;
    private const uint JoyErrNoError = 0; // JOYERR_NOERROR
    private const long RescanMs = 3000;

    private static string? _cachedKey;
    private static int _cachedId = -1;
    private static long _nextScanMs;
    private static readonly ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>¿Está apretado ahora el botón <paramref name="button"/> (1 a 36) del mando <paramref name="key"/>?</summary>
    public static bool IsDown(string? key, int button)
    {
        if (string.IsNullOrEmpty(key) || button is < 1 or > MaxButton || !OperatingSystem.IsWindows())
            return false;
        try
        {
            if (_cachedKey != key || _cachedId < 0 || Buttons(_cachedId) is not { } state)
            {
                // Mando nuevo o desconectado: se busca de nuevo, como mucho cada 3 s (consultar números vacíos es lento).
                var now = Environment.TickCount64;
                if (_cachedKey == key && now < _nextScanMs)
                    return false;
                _nextScanMs = now + RescanMs;
                _cachedKey = key;
                _cachedId = Connected().FirstOrDefault(p => p.Key == key, new Pad(-1, "", "")).Id;
                if (_cachedId < 0 || Buttons(_cachedId) is not { } found)
                    return false;
                state = found;
            }
            return (state & (1ul << (button - 1))) != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Los mandos conectados ahora.</summary>
    public static List<Pad> Connected()
    {
        var pads = new List<Pad>();
        if (!OperatingSystem.IsWindows())
            return pads;
        try
        {
            for (var id = 0; id < MaxPads; id++)
            {
                if (Buttons(id) is null)
                    continue;
                var caps = new JoyCaps();
                if (joyGetDevCapsW((nuint)id, ref caps, (uint)Marshal.SizeOf<JoyCaps>()) != JoyErrNoError)
                {
                    pads.Add(new Pad(id, $"#{id}", Core.Text.Tr.F("Mando {0}", id + 1)));
                    continue;
                }
                var key = $"VID_{caps.wMid:X4}&PID_{caps.wPid:X4}";
                var driver = (caps.szPname ?? "").TrimEnd('\0').Trim();
                if (!Names.ContainsKey(key))
                    Names[key] = OemName(key) ?? (driver.Length > 0 ? driver : Core.Text.Tr.F("Mando {0}", id + 1));
                pads.Add(new Pad(id, key, Names[key]));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Sin winmm: sin mandos.
        }
        return pads;
    }

    /// <summary>Estado de los botones de todos los mandos, para detectar el que se aprieta al elegir.</summary>
    public static Dictionary<int, ulong> Snapshot()
    {
        var all = new Dictionary<int, ulong>();
        foreach (var p in Connected())
        {
            if (Buttons(p.Id) is { } b)
                all[p.Id] = b;
        }
        return all;
    }

    /// <summary>
    /// El primer botón que se apretó desde <paramref name="before"/> (los que ya estaban apretados no cuentan): clave del
    /// mando y número de botón (1 a 36), o null.
    /// </summary>
    public static (string Key, int Button)? FirstNewPress(IReadOnlyDictionary<int, ulong> before)
    {
        foreach (var p in Connected())
        {
            if (Buttons(p.Id) is not { } now)
                continue;
            var fresh = now & ~before.GetValueOrDefault(p.Id);
            for (var b = 0; b < MaxButton; b++)
            {
                if ((fresh & (1ul << b)) != 0)
                    return (p.Key, b + 1);
            }
        }
        return null;
    }

    /// <summary>Cómo se muestra: "DualSense Wireless Controller · botón 5".</summary>
    public static string Label(string key, int button) => button switch
    {
        33 => Core.Text.Tr.F("{0} · cruceta arriba", NameOf(key)),
        34 => Core.Text.Tr.F("{0} · cruceta derecha", NameOf(key)),
        35 => Core.Text.Tr.F("{0} · cruceta abajo", NameOf(key)),
        36 => Core.Text.Tr.F("{0} · cruceta izquierda", NameOf(key)),
        _ => Core.Text.Tr.F("{0} · botón {1}", NameOf(key), button),
    };

    /// <summary>El nombre del mando de esa clave (aunque no esté conectado ahora).</summary>
    public static string NameOf(string key)
    {
        if (Names.TryGetValue(key, out var known))
            return known;
        var name = OemName(key) ?? key;
        Names[key] = name;
        return name;
    }

    /// <summary>
    /// El nombre que Windows guarda para ese mando (el que muestra "Configurar dispositivos de juego USB"): valor OEMName de
    /// MediaProperties\PrivateProperties\Joystick\OEM\VID_xxxx&amp;PID_xxxx, del usuario o del equipo. null si no hay.
    /// </summary>
    private static string? OemName(string key)
    {
        if (!OperatingSystem.IsWindows() || key.StartsWith('#'))
            return null;
        const string path = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\";
        try
        {
            foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            {
                using var k = hive.OpenSubKey(path + key);
                if (k?.GetValue("OEMName") is string s && s.Trim().Length > 0)
                    return s.Trim();
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Sin permiso para leerlo: el nombre del driver.
        }
        return null;
    }

    /// <summary>Botones (bits 0 a 31) y cruceta (bits 32 a 35), o null si el mando no responde.</summary>
    private static ulong? Buttons(int id)
    {
        var info = new JoyInfoEx { dwSize = (uint)Marshal.SizeOf<JoyInfoEx>(), dwFlags = JoyReturnButtons | JoyReturnPov };
        if (joyGetPosEx((uint)id, ref info) != JoyErrNoError)
            return null;
        return info.dwButtons | (ulong)PovBits(info.dwPOV) << 32;
    }

    /// <summary>
    /// Direcciones de la cruceta (bit 0 arriba, 1 derecha, 2 abajo, 3 izquierda) desde el ángulo del POV (0 a 35900, en
    /// centésimas de grado; 65535 = suelta). Cada dirección cubre ±67,5°: una diagonal (45°) cuenta para las dos.
    /// </summary>
    internal static uint PovBits(uint pov)
    {
        if (pov == PovCentered || pov >= 36000)
            return 0;
        var bits = 0u;
        for (var d = 0; d < 4; d++)
        {
            var diff = Math.Abs((int)pov - d * 9000) % 36000;
            if (Math.Min(diff, 36000 - diff) <= 6750)
                bits |= 1u << d;
        }
        return bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort wMid, wPid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] // MAXPNAMELEN
        public string szPname;
        public uint wXmin, wXmax, wYmin, wYmax, wZmin, wZmax, wNumButtons, wPeriodMin, wPeriodMax,
            wRmin, wRmax, wUmin, wUmax, wVmin, wVmax, wCaps, wMaxAxes, wNumAxes, wMaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] // MAXPNAMELEN
        public string szRegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] // MAX_JOYSTICKOEMVXDNAME
        public string szOEMVxD;
    }

    [DllImport("winmm.dll")]
    private static extern uint joyGetPosEx(uint uJoyID, ref JoyInfoEx pji);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint joyGetDevCapsW(nuint uJoyID, ref JoyCaps pjc, uint cbjc);
}
