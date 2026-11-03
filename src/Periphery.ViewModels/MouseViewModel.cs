using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Periphery.Core.Devices;
using Periphery.Core.Mouse;

namespace Periphery.ViewModels;

public sealed partial class DpiStageViewModel(MouseViewModel owner, int index) : ObservableObject
{
    public int Index { get; } = index;
    public string Label => $"{Index + 1}";

    [ObservableProperty] public partial int Dpi { get; set; }
    [ObservableProperty] public partial bool IsActive { get; set; }

    partial void OnDpiChanged(int value) => owner.OnStageEdited(this);

    partial void OnIsActiveChanged(bool value)
    {
        if (value) owner.ActiveStage = Index;
    }
}

public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class MouseViewModel : DeviceViewModel
{
    readonly ICompxMouse _mouse;
    RawDpi[] _rawStages = [];
    bool _sensorSleepEnabled;
    byte _sensorMode;

    public MouseViewModel(Peripheral device, ICompxMouse mouse, TimeProvider time) : base(device, time)
    {
        _mouse = mouse;
        var (min, max) = CompxDpi.Range(mouse.Sensor);
        DpiHint = CanEditDpi ? $"{min}–{max} DPI" : "DPI editing not supported for this sensor";
        LiftOffOptions = [.. CompxLiftOff.Levels(mouse.Sensor).Select(l => new Option<int>(l.Value, l.Label))];
    }

    public bool CanEditDpi => CompxDpi.CanEncode(_mouse.Sensor);
    public string DpiHint { get; }
    public string SensorName => _mouse.Sensor == MouseSensor.Unknown ? "Unknown sensor" : _mouse.Sensor.ToString();

    public IReadOnlyList<int> PollingOptions { get; } = [125, 250, 500, 1000, 2000, 4000, 8000];
    public IReadOnlyList<int> StageCountOptions { get; } = [1, 2, 3, 4, 5, 6, 7, 8];
    [ObservableProperty] public partial IReadOnlyList<int> DebounceOptions { get; set; } = [0, 1, 2, 3, 4, 5, 6, 8, 10, 15, 20];
    [ObservableProperty] public partial IReadOnlyList<Option<int>> SleepOptions { get; set; } =
        [new(10, "10 seconds"), new(30, "30 seconds"), new(60, "1 minute"), new(120, "2 minutes"), new(300, "5 minutes"), new(600, "10 minutes"), new(1200, "20 minutes")];
    [ObservableProperty] public partial IReadOnlyList<Option<int>> LiftOffOptions { get; set; }

    public ObservableCollection<DpiStageViewModel> Stages { get; } = [];

    [ObservableProperty] public partial bool IsOnline { get; set; }
    [ObservableProperty] public partial int? BatteryPercent { get; set; }
    [ObservableProperty] public partial bool Charging { get; set; }
    [ObservableProperty] public partial string? Firmware { get; set; }
    [ObservableProperty] public partial int PollingHz { get; set; }
    [ObservableProperty] public partial int StageCount { get; set; }
    [ObservableProperty] public partial int ActiveStage { get; set; }
    [ObservableProperty] public partial int DebounceMs { get; set; }
    [ObservableProperty] public partial bool MotionSync { get; set; }
    [ObservableProperty] public partial bool AngleSnapping { get; set; }
    [ObservableProperty] public partial bool RippleControl { get; set; }
    [ObservableProperty] public partial bool LongDistance { get; set; }
    [ObservableProperty] public partial Option<int>? Sleep { get; set; }
    [ObservableProperty] public partial Option<int>? LiftOff { get; set; }

    protected override async Task LoadCoreAsync()
    {
        ApplySkin();
        var status = await _mouse.ReadStatusAsync();
        IsOnline = status.Online;
        if (!status.Online || status.Settings is not { } s)
        {
            Badge = "asleep";
            return;
        }

        BatteryPercent = status.Battery?.Percent;
        Charging = status.Battery?.Charging ?? false;
        Badge = BatteryPercent is { } b ? $"{b}%" : null;
        Firmware = status.FirmwareVersion;

        _rawStages = [.. s.Stages];
        _sensorSleepEnabled = s.SensorSleepEnabled;
        _sensorMode = s.SensorMode;

        PollingHz = s.PollingHz;
        if (!DebounceOptions.Contains(s.DebounceMs)) DebounceOptions = [.. DebounceOptions.Append(s.DebounceMs).Order()];
        DebounceMs = s.DebounceMs;
        MotionSync = s.MotionSync;
        AngleSnapping = s.AngleSnapping;
        RippleControl = s.RippleControl;
        LongDistance = s.LongDistance;
        if (SleepOptions.All(o => o.Value != s.LedOffSeconds))
            SleepOptions = [.. SleepOptions.Append(new(s.LedOffSeconds, $"{s.LedOffSeconds} seconds")).OrderBy(o => o.Value)];
        Sleep = SleepOptions.First(o => o.Value == s.LedOffSeconds);
        if (LiftOffOptions.All(o => o.Value != s.LiftOff))
            LiftOffOptions = [.. LiftOffOptions, new(s.LiftOff, $"Level {s.LiftOff}")];
        LiftOff = LiftOffOptions.First(o => o.Value == s.LiftOff);
        StageCount = s.StageCount;
        ActiveStage = Math.Clamp(s.ActiveStage, 0, s.StageCount - 1);
        RebuildStages();
    }

    /// <summary>
    /// Shows the colourway picked in ATK HUB (it isn't stored on the mouse). Re-read on every load,
    /// so a change made there shows up the next time the flyout opens.
    /// </summary>
    void ApplySkin()
    {
        var skin = AtkMouseSkins.Find(Name);
        ShowSkin(skin?.Name, skin?.Swatch);
    }

    protected override string LoadedSummary => !IsOnline ? "Asleep"
        : BatteryPercent is { } battery ? $"{battery}%{(Charging ? " · charging" : "")}"
        : "Online";

    protected override bool HasPanel => IsOnline;

    protected override string? Footer => $"{SensorName} · firmware {Firmware}";

    static ChoiceOption[] OptionsOf(IEnumerable<Option<int>> options) => [.. options.Select(o => new ChoiceOption(o.Value, o.Label))];
    static ChoiceOption[] OptionsOf(IEnumerable<int> values, string unit) => [.. values.Select(v => new ChoiceOption(v, $"{v}{unit}"))];

    protected override IReadOnlyList<Control> Cards()
    {
        if (!IsOnline) return [new AwayControl("power", "Mouse", "Asleep", "Move it, then retry") { Anchor = "mouse.top" }];
        List<Control> cards = [new BatteryControl("battery", "Battery", BatteryPercent, Charging ? "charging" : null) { Anchor = "mouse.rear" }];
        if (Finish is not null) cards.Add(new InfoControl("finish", "Colourway", Finish) { Swatch = Swatch, Source = "Picked in ATK HUB", Anchor = "mouse.top" });
        cards.Add(new ChoiceControl("activeStage", "DPI", ActiveStage, [.. Stages.Select(s => new ChoiceOption(s.Index, $"{s.Dpi} DPI · stage {s.Index + 1}"))]) { Anchor = "mouse.wheel" });
        cards.Add(new ToggleControl("motionSync", "Motion sync", MotionSync) { Anchor = "mouse.front" });
        cards.Add(new ChoiceControl("pollingHz", "Polling rate", PollingHz, OptionsOf(PollingOptions, " Hz")) { Anchor = "mouse.nose" });
        cards.Add(new ChoiceControl("liftOff", "Lift-off distance", LiftOff?.Value, OptionsOf(LiftOffOptions)) { Anchor = "mouse.base" });
        cards.Add(new ChoiceControl("debounceMs", "Button debounce", DebounceMs, OptionsOf(DebounceOptions, " ms")) { Anchor = "mouse.left" });
        cards.Add(new ChoiceControl("sleep", "Sleep after", Sleep?.Value, OptionsOf(SleepOptions)) { Anchor = "mouse.side" });
        return cards;
    }

    protected override IReadOnlyList<ControlSection> Sections() =>
    [
        new("DPI",
        [
            new ChoiceControl("stageCount", "DPI stages", StageCount, OptionsOf(StageCountOptions, "")),
            new StagesControl("stages", "Stages", ActiveStage, [.. Stages.Select(s => s.Dpi)], CanEditDpi),
        ], DpiHint),
        new("Sensor",
        [
            new ChoiceControl("pollingHz", "Polling rate", PollingHz, OptionsOf(PollingOptions, " Hz")),
            new ChoiceControl("liftOff", "Lift-off distance", LiftOff?.Value, OptionsOf(LiftOffOptions)),
            new ChoiceControl("debounceMs", "Button debounce", DebounceMs, OptionsOf(DebounceOptions, " ms")),
            new ChoiceControl("sleep", "Sleep after", Sleep?.Value, OptionsOf(SleepOptions)),
            new ToggleControl("motionSync", "Motion sync", MotionSync),
            new ToggleControl("angleSnapping", "Angle snapping", AngleSnapping),
            new ToggleControl("rippleControl", "Ripple control", RippleControl),
            new ToggleControl("longDistance", "Long-distance mode", LongDistance),
        ]),
    ];

    protected override void SetCore(string key, JsonElement value)
    {
        switch (key)
        {
            case "pollingHz": PollingHz = OneOf(PollingOptions, value.GetInt32()); break;
            case "liftOff": LiftOff = LiftOffOptions.First(o => o.Value == value.GetInt32()); break;
            case "debounceMs": DebounceMs = OneOf(DebounceOptions, value.GetInt32()); break;
            case "sleep": Sleep = SleepOptions.First(o => o.Value == value.GetInt32()); break;
            case "motionSync": MotionSync = value.GetBoolean(); break;
            case "angleSnapping": AngleSnapping = value.GetBoolean(); break;
            case "rippleControl": RippleControl = value.GetBoolean(); break;
            case "longDistance": LongDistance = value.GetBoolean(); break;
            case "stageCount": StageCount = OneOf(StageCountOptions, value.GetInt32()); break;
            case "activeStage": ActiveStage = Stages[value.GetInt32()].Index; break;
            case "stages":
                if (value.TryGetProperty("active", out var active)) ActiveStage = Stages[active.GetInt32()].Index;
                else Stages[value.GetProperty("index").GetInt32()].Dpi = value.GetProperty("dpi").GetInt32();
                break;
            default: throw new InvalidOperationException($"unknown mouse setting {key}");
        }
    }

    void RebuildStages()
    {
        _rebuilding = true;
        Stages.Clear();
        for (int i = 0; i < StageCount; i++)
        {
            var decoded = CompxDpi.Decode(_mouse.Sensor, _rawStages[i]);
            var stage = new DpiStageViewModel(this, i)
            {
                Dpi = decoded?.X ?? 0,
                IsActive = i == ActiveStage,
            };
            Stages.Add(stage);
        }
        _rebuilding = false;
    }

    bool _rebuilding;

    internal void OnStageEdited(DpiStageViewModel stage)
    {
        if (Loading || _rebuilding || !CanEditDpi || _rawStages.Length == 0) return;
        var snapped = CompxDpi.Snap(_mouse.Sensor, stage.Dpi);
        if (snapped != stage.Dpi)
        {
            stage.Dpi = snapped; // re-enters with the snapped value
            return;
        }
        // Each EEPROM block holds two stages and is its own write, so a failed block rolls back only its stages.
        int index = stage.Index, block = index / CompxMouse.StagesPerBlock;
        var before = _rawStages[index];
        _rawStages[index] = CompxDpi.Encode(_mouse.Sensor, snapped);
        RawDpi first = _rawStages[block * CompxMouse.StagesPerBlock], second = _rawStages[block * CompxMouse.StagesPerBlock + 1];
        ApplyDebounced($"dpi{block}", () => _mouse.SetStageBlockAsync(block, first, second), "DPI", () =>
        {
            _rawStages[index] = before;
            RebuildStages();
        }, 400);
    }

    partial void OnPollingHzChanged(int oldValue, int newValue) => ApplyRateAndStages(() => PollingHz = oldValue);

    partial void OnStageCountChanged(int oldValue, int newValue)
    {
        if (Loading) return;
        ActiveStage = Math.Min(ActiveStage, newValue - 1);
        RebuildStages();
        ApplyRateAndStages(() =>
        {
            StageCount = oldValue;
            RebuildStages();
        });
    }

    partial void OnActiveStageChanged(int oldValue, int newValue)
    {
        foreach (var stage in Stages) stage.IsActive = stage.Index == newValue;
        ApplyRateAndStages(() => ActiveStage = oldValue);
    }

    void ApplyRateAndStages(Action undo)
    {
        if (Loading || StageCount == 0) return;
        int hz = PollingHz, count = StageCount, active = ActiveStage;
        Apply("rateAndStages", () => _mouse.SetRateAndStagesAsync(hz, count, active), "polling rate / DPI stage", undo);
    }

    partial void OnDebounceMsChanged(int oldValue, int newValue) => ApplyFunction(() => DebounceMs = oldValue);
    partial void OnMotionSyncChanged(bool oldValue, bool newValue) => ApplyFunction(() => MotionSync = oldValue);
    partial void OnAngleSnappingChanged(bool oldValue, bool newValue) => ApplyFunction(() => AngleSnapping = oldValue);
    partial void OnRippleControlChanged(bool oldValue, bool newValue) => ApplyFunction(() => RippleControl = oldValue);

    partial void OnSleepChanged(Option<int>? oldValue, Option<int>? newValue) => ApplyFunction(() => Sleep = oldValue);

    /// <summary>
    /// ATK HUB writes the sleep time to the sensor-sleep block too, so each write sends both blocks.
    /// The sensor-sleep block goes first: the flyout shows only function-block values, so if only
    /// the first write lands the undo still matches the device.
    /// </summary>
    void ApplyFunction(Action undo)
    {
        if (Loading || Sleep is null) return;
        int debounce = DebounceMs, sleep = Sleep.Value;
        bool sync = MotionSync, snap = AngleSnapping, ripple = RippleControl, sensorSleep = _sensorSleepEnabled;
        byte mode = _sensorMode;
        Apply("function", async () =>
        {
            await _mouse.SetPerformanceAsync(sensorSleep, sleep, mode);
            await _mouse.SetFunctionAsync(debounce, sync, sleep, snap, ripple);
        }, "sensor settings", undo);
    }

    partial void OnLiftOffChanged(Option<int>? oldValue, Option<int>? newValue)
    {
        if (newValue is not null) Apply("liftOff", () => _mouse.SetLiftOffAsync((byte)newValue.Value), "lift-off distance", () => LiftOff = oldValue);
    }

    partial void OnLongDistanceChanged(bool oldValue, bool newValue) =>
        Apply("longDistance", () => _mouse.SetLongDistanceAsync(newValue), "long-distance mode", () => LongDistance = oldValue);
}
