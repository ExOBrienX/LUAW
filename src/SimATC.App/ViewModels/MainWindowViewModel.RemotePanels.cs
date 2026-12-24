using System.Globalization;

using SimATC.Core.Atc;
using SimATC.Core.Comms;
using SimATC.Core.Geo;
using SimATC.Core.Plan;
using SimATC.Core.Remote;
using SimATC.Core.Text;

namespace SimATC.App.ViewModels;

/// <summary>
/// Segunda pantalla, parte D (ADR-220): los avisos del PC (con bep en el móvil), el panel Plan de vuelo, el pushback manual
/// y los ajustes rápidos. El móvil solo elige entre lo que LUAW le mandó: aquí se vuelve a buscar cada opción en las listas
/// actuales y, si ya no está, no se hace nada.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private long _toastSeq;
    private long _noticeSeq;
    private NoticeDialog? _noticeSeen;
    private byte[]? _remoteAlertSent, _remotePlanSent, _remotePushSent, _remoteCfgSent;
    private double _remotePanelsAtS = double.NegativeInfinity;

    /// <summary>Lo que se reenvía de una vez al conectar o al cambiar algo desde el móvil.</summary>
    private void ResetRemotePanels()
    {
        _remoteAlertSent = _remotePlanSent = _remotePushSent = _remoteCfgSent = null;
        _remotePanelsAtS = double.NegativeInfinity;
    }

    /// <summary>
    /// Cada tick (5 Hz): avisos y pushback siempre (cambian rápido y son chicos); el plan y los ajustes cada medio segundo.
    /// Solo se manda lo que cambió.
    /// </summary>
    private void PublishRemotePanels()
    {
        if (_remote is not { } server)
            return;
        Send(RemotePanelFeed.Alert(RemoteNoticeNow(), ToastText is { Length: > 0 } t ? new RemoteToast(_toastSeq, t) : null),
            ref _remoteAlertSent, server.PublishAlert);
        Send(RemotePanelFeed.Pushback(RemotePushNow()), ref _remotePushSent, server.PublishPush);
        var now = _atcClock.Elapsed.TotalSeconds;
        if (now - _remotePanelsAtS < 0.5)
            return;
        _remotePanelsAtS = now;
        Send(RemotePanelFeed.FlightPlan(RemotePlanNow()), ref _remotePlanSent, server.PublishFlightPlan);
        Send(RemotePanelFeed.Settings(RemoteSettingsNow()), ref _remoteCfgSent, server.PublishSettings);
    }

    private static void Send(byte[] bytes, ref byte[]? last, Action<ReadOnlyMemory<byte>> publish)
    {
        if (last is { } l && l.AsSpan().SequenceEqual(bytes))
            return;
        last = bytes;
        publish(bytes);
    }

    // ---- Avisos ----

    private RemoteNotice? RemoteNoticeNow()
    {
        if (!ReferenceEquals(Notice, _noticeSeen))
        {
            _noticeSeen = Notice;
            if (Notice is not null)
                _noticeSeq++;
        }
        return Notice is { Remote: true } n ? new RemoteNotice(_noticeSeq, n.Title, n.Text, n.Primary, n.Secondary, n.Danger) : null;
    }

    /// <summary>"p:id" o "s:id": solo si ese aviso sigue abierto (otro pudo haberlo contestado en el PC).</summary>
    private void AnswerRemoteNotice(string value)
    {
        if (Notice is not { Remote: true } || !long.TryParse(value.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id != _noticeSeq)
            return;
        if (value[0] == 'p')
            NoticePrimaryCommand.Execute(null);
        else if (Notice.HasSecondary)
            NoticeSecondaryCommand.Execute(null);
    }

    // ---- Plan de vuelo ----

    private RemoteFlightPlanView RemotePlanNow()
    {
        var summary = new List<RemoteRow>(PlanSummaryRows.Count);
        foreach (var r in PlanSummaryRows)
            summary.Add(new RemoteRow(r.Name, r.Value));
        var fixes = new List<RemoteFix>(PlanFixes.Count);
        foreach (var f in PlanFixes)
            fixes.Add(new RemoteFix(f.Ident, f.Airway, f.Altitude, f.IsSidStar));
        return new RemoteFlightPlanView(
            HasPlan, PlanTitle, PlanStatus, PlanLoading, LoadSimBriefCommand.CanExecute(null) && _settings.SimBriefUser is { Length: > 0 },
            PlanWarnings, summary, RunwayNote, ProcedureStatus,
            new RemoteRunwayPick(DepartureRunwayOptions, SelectedDepartureRunway?.Ident, CanPickDepartureRunway, DepartureRunwayHint),
            Procedure(SidChoices, SelectedSid, SidTransitions, SelectedSidTransition, SidWhy, SidOthers, SidLegs),
            new RemoteRunwayPick(ArrivalRunwayOptions, SelectedArrivalRunway?.Ident, CanPickArrivalRunway, ArrivalRunwayHint),
            Procedure(StarChoices, SelectedStar, StarTransitions, SelectedStarTransition, StarWhy, StarOthers, StarLegs),
            Procedure(ApproachChoices, SelectedApproach, ApproachTransitions, SelectedApproachTransition, ApproachWhy, [], ApproachLegs),
            fixes);
    }

    private static RemoteProcedurePick Procedure(IReadOnlyList<Choice<ProcedureAdvice?>> choices, Choice<ProcedureAdvice?>? selected,
        IReadOnlyList<string> transitions, string? transition, IReadOnlyList<string> why, IReadOnlyList<string> others,
        IReadOnlyList<LegRow> legs)
    {
        var labels = new List<string>(choices.Count);
        foreach (var c in choices)
            labels.Add(c.Label);
        return new RemoteProcedurePick(labels, selected?.Label, transitions, transition, why, others, legs);
    }

    /// <summary>Elegir en el panel del plan, como en los desplegables del PC.</summary>
    private void PickFromRemote(string value)
    {
        var (field, option) = RemoteCommands.Split(value);
        switch (field)
        {
            case "deprwy" when CanPickDepartureRunway && FindRunway(DepartureRunwayOptions, option) is { } r:
                SelectedDepartureRunway = r;
                break;
            case "arrrwy" when CanPickArrivalRunway && FindRunway(ArrivalRunwayOptions, option) is { } r:
                SelectedArrivalRunway = r;
                break;
            case "sid" when FindChoice(SidChoices, option) is { } c:
                SelectedSid = c;
                break;
            case "star" when FindChoice(StarChoices, option) is { } c:
                SelectedStar = c;
                break;
            case "appr" when FindChoice(ApproachChoices, option) is { } c:
                SelectedApproach = c;
                break;
            case "sidtr" when Contains(SidTransitions, option):
                SelectedSidTransition = option;
                break;
            case "startr" when Contains(StarTransitions, option):
                SelectedStarTransition = option;
                break;
            case "apprtr" when Contains(ApproachTransitions, option):
                SelectedApproachTransition = option;
                break;
        }

        static RunwayOption? FindRunway(IReadOnlyList<RunwayOption> list, string ident)
        {
            foreach (var r in list)
            {
                if (r.Ident == ident)
                    return r;
            }
            return null;
        }

        static Choice<ProcedureAdvice?>? FindChoice(IReadOnlyList<Choice<ProcedureAdvice?>> list, string label)
        {
            foreach (var c in list)
            {
                if (c.Label == label)
                    return c;
            }
            return null;
        }

        static bool Contains(IReadOnlyList<string> list, string s)
        {
            foreach (var x in list)
            {
                if (x == s)
                    return true;
            }
            return false;
        }
    }

    private void PlanFromRemote(string action)
    {
        switch (action)
        {
            case RemoteCommands.PlanSimBrief when _settings.SimBriefUser is { Length: > 0 } && LoadSimBriefCommand.CanExecute(null):
                LoadSimBriefCommand.Execute(null);
                break;
            case RemoteCommands.PlanReload when HasPlan:
                ReloadProceduresCommand.Execute(null);
                break;
            case RemoteCommands.PlanClear when HasPlan:
                // El móvil ya pidió confirmación en su pantalla.
                ClearPlanCommand.Execute(null);
                break;
        }
    }

    // ---- Pushback ----

    private RemotePushView? RemotePushNow()
    {
        var vm = _pushbackVm;
        if (vm is null)
            return Comms.CanPlanPushback || Comms.HasAutoPushback
                ? new RemotePushView(Comms.CanPlanPushback, Comms.AutoPushbackText, false, "", 0, 0, 0, 0, "", "", "", "", "", false, false, false,
                    false, 0, "", [])
                : null;
        var path = new List<GeoPoint>();
        if (_graph is { } graph)
        {
            foreach (var p in vm.Plan.Path.Points)
                path.Add(graph.Projection.ToGeo(p));
        }
        var turn = vm.TailLeft ? "left" : vm.TailRight ? "right" : "straight";
        var level = vm.IsOk ? "ok" : vm.IsWarning ? "warn" : "bad";
        return new RemotePushView(Comms.CanPlanPushback, Comms.AutoPushbackText, true, turn,
            (int)Math.Round(vm.StraightM), (int)Math.Round(vm.TurnDeg), (int)Math.Round(vm.RadiusM), (int)Math.Round(vm.FinalStraightM),
            vm.LengthText, vm.EndHeadingText, vm.EndCardinalText, vm.StatusText, level, vm.CanStart, vm.CanEdit, vm.IsPushing, vm.IsDone,
            Math.Round(vm.PushProgress, 2), vm.CrewStatus, path, Math.Round(vm.Plan.EndHeadingDeg, 1));
    }

    /// <summary>Lo mismo que los botones y deslizadores del planificador (con sus mismos rangos y pasos).</summary>
    private void PushFromRemote(string value)
    {
        if (value == "open")
        {
            if (Comms.CanPlanPushback)
                OpenPushbackPlanner();
            return;
        }
        if (value == "start" && _pushbackVm is null)
        {
            // Sin el planificador abierto: el pushback automático, si LUAW lo ofrece.
            if (Comms.HasAutoPushback)
                Comms.AutoPushbackCommand.Execute(null);
            return;
        }
        if (_pushbackVm is not { } vm)
            return;
        var (key, raw) = RemoteCommands.Split(value, '=');
        var n = int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
        switch (key)
        {
            case "start":
                vm.StartPushbackCommand.Execute(null);
                break;
            case "stop":
                vm.StopCommand.Execute(null);
                break;
            case "reset":
                vm.ResetCommand.Execute(null);
                break;
            case "close":
                vm.CloseNow();
                break;
            case RemoteCommands.PushTo when vm.CanEdit && _graph is { } g
                                            && RemoteCommands.TryParsePushTo(raw, out var at, out var hdg):
                vm.PlaceEnd(g.Projection.ToLocal(at), GeoMath.NormalizeDeg(hdg));
                break;
            case "left" or "straight" or "right":
                vm.SetTurnCommand.Execute(key);
                break;
            case "len" when vm.CanEdit:
                vm.StraightM = Snap(n, 0, 80, 5);
                break;
            case "deg" when vm.CanEdit:
                vm.TurnDeg = Snap(n, 5, 180, 5);
                break;
            case "rad" when vm.CanEdit:
                vm.RadiusM = Snap(n, 8, 60, 1);
                break;
            case "end" when vm.CanEdit:
                vm.FinalStraightM = Snap(n, 0, 60, 1);
                break;
        }

        static double Snap(int v, int min, int max, int step) => Math.Clamp((int)Math.Round(v / (double)step) * step, min, max);
    }

    // ---- Ajustes rápidos ----

    private List<RemoteSetting> RemoteSettingsNow()
    {
        string voice = Tr.T("Voz"), traffic = Tr.T("Tráfico"), atc = "ATC", radio = Tr.T("Radio"), copilot = Tr.T("Copiloto");
        return
        [
            Bool("voice", voice, Tr.T("Voz activada"), VoiceEnabled),
            new RemoteSetting("volume", voice, Tr.T("Volumen"), "num", ((int)VoiceVolumePercent).ToString(CultureInfo.InvariantCulture), Min: 0,
                Max: 100, Step: 5),
            Bool("sound", voice, Tr.T("Sonido corto cuando el ATC me habla"), MessageSound),
            Pick("traffic", traffic, Tr.T("Nivel de tráfico"), TrafficLevelChoices, SelectedTrafficLevel),
            Bool("autotraffic", traffic, Tr.T("Tráfico automático: al cargar un aeropuerto se llena solo y empiezan las salidas y llegadas"),
                AutoTraffic),
            Pick("strict", atc, Tr.T("Exigencia de las colaciones"), StrictnessChoices, SelectedStrictness),
            Pick("approach", atc, Tr.T("Vigilancia de la aproximación (altura, senda y motor y al aire si no estás estabilizado)"),
                ApproachWatchChoices, SelectedApproachWatch),
            Bool("planrwy", atc, Tr.T("Respetar las pistas del plan de SimBrief"), UsePlanRunways),
            Pick("tuneradio", radio, Tr.T("Radio de los botones «Sintonizar»"), TuneRadioChoices, SelectedTuneRadio),
            Bool("standby", radio, Tr.T("«Sintonizar» deja la frecuencia en standby (la pasas a activa con ⇄, más realista)"), TuneToStandby),
            Pick("readbacks", copilot, Tr.T("Colaciona por mí"), CopilotReadbackChoices, SelectedCopilotReadbacks),
            Bool("routine", copilot, Tr.T("Hace los llamados de rutina (autorización, pushback, rodaje, listo para salida)"), CopilotRoutineCalls),
            Bool("rescue", copilot, Tr.T("Contesta por mí si no colaciono a tiempo"), CopilotRescue),
            Bool("tunecom", copilot, Tr.T("Sintoniza la frecuencia: al colacionar un cambio y antes de hablar o de preguntarme"), CopilotTunesCom1),
            Bool("askclr", copilot, Tr.T("La autorización IFR"), CopilotAskClearance),
            Bool("askpush", copilot, Tr.T("El pushback"), CopilotAskPushback),
            Bool("asktaxi", copilot, Tr.T("El rodaje (si no: al terminar el pushback, con motores encendidos)"), CopilotAskTaxi),
            Bool("askready", copilot, Tr.T("«Listo para salida» (si no: al detenerme en el punto de espera)"), CopilotAskReady),
        ];

        static RemoteSetting Bool(string key, string group, string label, bool on) => new(key, group, label, "bool", on ? "1" : "0");

        static RemoteSetting Pick<T>(string key, string group, string label, IReadOnlyList<Choice<T>> choices, Choice<T>? selected)
        {
            var options = new List<string>(choices.Count);
            foreach (var c in choices)
                options.Add(c.Label);
            return new RemoteSetting(key, group, label, "choice", selected?.Label ?? "", options);
        }
    }

    /// <summary>Un ajuste desde el móvil: el mismo setter que el control del PC (guarda la configuración igual).</summary>
    private void SetFromRemote(string value)
    {
        var (key, v) = RemoteCommands.Split(value);
        var on = v == "1";
        switch (key)
        {
            case "voice": VoiceEnabled = on; break;
            case "volume" when int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var vol):
                VoiceVolumePercent = Math.Clamp(vol, 0, 100);
                break;
            case "sound": MessageSound = on; break;
            case "traffic" when Label(TrafficLevelChoices, v) is { } c: SelectedTrafficLevel = c; break;
            case "autotraffic": AutoTraffic = on; break;
            case "strict" when Label(StrictnessChoices, v) is { } c: SelectedStrictness = c; break;
            case "approach" when Label(ApproachWatchChoices, v) is { } c: SelectedApproachWatch = c; break;
            case "planrwy": UsePlanRunways = on; break;
            case "tuneradio" when Label(TuneRadioChoices, v) is { } c: SelectedTuneRadio = c; break;
            case "standby": TuneToStandby = on; break;
            case "readbacks" when Label(CopilotReadbackChoices, v) is { } c: SelectedCopilotReadbacks = c; break;
            case "routine": CopilotRoutineCalls = on; break;
            case "rescue": CopilotRescue = on; break;
            case "tunecom": CopilotTunesCom1 = on; break;
            case "askclr": CopilotAskClearance = on; break;
            case "askpush": CopilotAskPushback = on; break;
            case "asktaxi": CopilotAskTaxi = on; break;
            case "askready": CopilotAskReady = on; break;
        }

        static Choice<T>? Label<T>(IReadOnlyList<Choice<T>> list, string label)
        {
            foreach (var c in list)
            {
                if (c.Label == label)
                    return c;
            }
            return null;
        }
    }
}
