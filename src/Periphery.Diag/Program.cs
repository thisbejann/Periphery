using Periphery.Core;
using Periphery.Core.Headset;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;

// Read-only dump of every detected peripheral and its current settings.
using var manager = new DeviceManager();
await manager.RescanAsync();

foreach (var device in manager.Devices)
{
    Console.WriteLine($"== {device.Kind}: {device.Name}  [{device.Detail}]");
    try
    {
        switch (device)
        {
            case CompxMouse mouse:
                var status = await mouse.ReadStatusAsync();
                Console.WriteLine($"   sensor={mouse.Sensor} online={status.Online} firmware={status.FirmwareVersion}");
                if (AtkMouseSkins.Find(mouse.Name) is { } skin) Console.WriteLine($"   skin={skin.Name} ({skin.Swatch}, from ATK HUB)");
                if (status.Battery is { } b) Console.WriteLine($"   battery={b.Percent}% charging={b.Charging}");
                if (status.Settings is { } s)
                {
                    var dpis = s.Stages.Take(s.StageCount)
                        .Select(r => CompxDpi.Decode(mouse.Sensor, r) is { } d ? (d.X == d.Y ? $"{d.X}" : $"{d.X}x{d.Y}") : $"raw({r.X},{r.Y},{r.Ex})");
                    Console.WriteLine($"   polling={s.PollingHz}Hz stages=[{string.Join(", ", dpis)}] active={s.ActiveStage + 1}");
                    Console.WriteLine($"   debounce={s.DebounceMs}ms motionSync={s.MotionSync} angleSnap={s.AngleSnapping} ripple={s.RippleControl} ledOff={s.LedOffSeconds}s");
                    Console.WriteLine($"   sensorSleep={s.SensorSleepEnabled}/{s.SensorSleepSeconds}s sensorMode={s.SensorMode} liftOff={s.LiftOff} longDistance={s.LongDistance}");
                }
                break;

            case EvisionKeyboard keyboard:
                var c = await keyboard.ReadConfigAsync();
                Console.WriteLine($"   effect={c[EvisionConfig.LedMode]} brightness={c[EvisionConfig.Brightness]} speed={c[EvisionConfig.Speed]} direction={c[EvisionConfig.Direction]} colorful={c[EvisionConfig.Colorful]}");
                Console.WriteLine($"   color=#{c[EvisionConfig.Red]:X2}{c[EvisionConfig.Green]:X2}{c[EvisionConfig.Blue]:X2} winLock={c[EvisionConfig.WinLock]} wasdSwap={c[EvisionConfig.WasdSwap]} polling={c[EvisionConfig.PollingRate]}");
                break;

            case RongyuanKeyboard akko:
                await DumpRongyuan(akko);
                break;

            case CMediaHeadset cmedia:
                await DumpEndpoints(cmedia);
                if (cmedia.ReadBatteryAsync() is { } read) Console.WriteLine($"   {await read}");
                Console.WriteLine($"   eqEnabled={await cmedia.GetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker)} eq=[{string.Join(", ", await cmedia.GetEqAsync())}]");
                foreach (var t in CMediaHeadset.Toggles)
                    Console.WriteLine($"   {t.Label}: {await cmedia.GetToggleAsync(t.Property, t.Target)}");
                break;

            case AudioHeadset headset:
                await DumpEndpoints(headset);
                if (headset.ReadBatteryAsync() is { } battery) Console.WriteLine($"   {await battery}");
                break;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"   error: {ex.Message}");
    }
}

// --rewrite: write every current value back unchanged and confirm a re-read matches.
// Exercises all write paths without altering the devices. "--rewrite keyboard" does only that kind.
if (args.Contains("--rewrite"))
{
    var only = args.SkipWhile(a => a != "--rewrite").Skip(1).FirstOrDefault();
    foreach (var device in manager.Devices)
    {
        if (only is not null && !only.Equals(device.Kind.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
        try
        {
            switch (device)
            {
                case CompxMouse mouse when (await mouse.ReadStatusAsync()).Settings is { } s:
                    await mouse.SetRateAndStagesAsync(s.PollingHz, s.StageCount, s.ActiveStage);
                    await mouse.SetStagesAsync(s.Stages);
                    await mouse.SetFunctionAsync(s.DebounceMs, s.MotionSync, s.LedOffSeconds, s.AngleSnapping, s.RippleControl);
                    await mouse.SetPerformanceAsync(s.SensorSleepEnabled, s.SensorSleepSeconds, s.SensorMode);
                    await mouse.SetLiftOffAsync(s.LiftOff);
                    await mouse.SetLongDistanceAsync(s.LongDistance);
                    var after = await mouse.ReadSettingsAsync();
                    Console.WriteLine($"mouse rewrite: {(Same(s, after) ? "OK, unchanged" : $"MISMATCH\n  before {s}\n  after  {after}")}");
                    break;
                case CompxMouse:
                    Console.WriteLine("mouse rewrite: skipped (mouse asleep)");
                    break;

                case EvisionKeyboard keyboard:
                    var before = await keyboard.ReadConfigAsync();
                    await keyboard.WriteConfigAsync(before);
                    var reread = await keyboard.ReadConfigAsync();
                    var diffs = Enumerable.Range(0, 56).Where(i => before[i] != reread[i]).ToList();
                    Console.WriteLine($"keyboard rewrite: {(diffs.Count == 0 ? "OK, unchanged" : "changed bytes " + string.Join(",", diffs))}");
                    break;

                case RongyuanKeyboard akko when (await akko.ReadStatusAsync()).Online:
                    // Each write reads itself back and throws on a mismatch, which stops the rest.
                    var light = await akko.ReadLightingAsync();
                    await akko.WriteLightingAsync(light);
                    Console.WriteLine($"keyboard lighting rewrite: OK, unchanged ({light})");
                    if (await akko.ReadPollingHzAsync() is { } rate)
                    {
                        await akko.WritePollingHzAsync(rate);
                        Console.WriteLine($"keyboard polling rewrite: OK, unchanged ({rate} Hz)");
                    }
                    var sleep = await akko.ReadSleepAsync();
                    await akko.WriteSleepAsync(sleep);
                    Console.WriteLine($"keyboard sleep rewrite: OK, unchanged ({sleep})");
                    break;
                case RongyuanKeyboard:
                    Console.WriteLine("keyboard rewrite: skipped (keyboard asleep)");
                    break;

                case CMediaHeadset cmedia:
                    var eq = await cmedia.GetEqAsync();
                    for (int i = 0; i < eq.Length; i++) await cmedia.SetEqBandAsync(i, eq[i]);
                    var eqOn = await cmedia.GetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker) ?? false;
                    await cmedia.SetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker, eqOn);
                    var toggles = new List<bool?>();
                    foreach (var t in CMediaHeadset.Toggles)
                    {
                        var v = await cmedia.GetToggleAsync(t.Property, t.Target);
                        if (v is { } on) await cmedia.SetToggleAsync(t.Property, t.Target, on);
                        toggles.Add(v);
                    }
                    var eqAfter = await cmedia.GetEqAsync();
                    var togglesAfter = new List<bool?>();
                    foreach (var t in CMediaHeadset.Toggles) togglesAfter.Add(await cmedia.GetToggleAsync(t.Property, t.Target));
                    bool same = eq.SequenceEqual(eqAfter) && toggles.SequenceEqual(togglesAfter)
                        && eqOn == (await cmedia.GetToggleAsync(CMediaHeadset.EqEnabled, CMediaTarget.Speaker) ?? false);
                    Console.WriteLine($"headset rewrite: {(same ? "OK, unchanged" : "MISMATCH")}");
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{device.Kind} rewrite error: {ex.Message}");
        }
    }
}

static bool Same(MouseSettings a, MouseSettings b) =>
    a with { Stages = [] } == b with { Stages = [] } && a.Stages.SequenceEqual(b.Stages);

static async Task DumpRongyuan(RongyuanKeyboard keyboard)
{
    var status = await keyboard.ReadStatusAsync();
    Console.WriteLine($"   online={status.Online} battery={status.Battery}% paired={status.Paired}");
    if (!status.Online) return;

    if (status.Identity is { } id)
    {
        var rf = await keyboard.ReadRfVersionAsync();
        Console.WriteLine($"   model id={id.DeviceId} name={AkkoModelCatalog.Find(id.DeviceId)?.Name ?? "?"}");
        Console.WriteLine($"   firmware=0x{id.Firmware:X4} rf={(rf > 0 ? $"0x{rf:X4}" : "none")} bootloader={id.InBootloader}");
    }

    var lighting = await keyboard.ReadLightingAsync();
    Console.WriteLine($"   effect={lighting.EffectName} brightness={lighting.Brightness} speed={lighting.Speed} option={lighting.Option} color={lighting.ShownColor}");
    Console.WriteLine($"   polling={(await keyboard.ReadPollingHzAsync() is { } hz ? $"{hz}Hz" : "unknown")}");
    var sleep = await keyboard.ReadSleepAsync();
    Console.WriteLine($"   sleep bt={sleep.BluetoothSleep}s 2.4g={sleep.WirelessSleep}s deepSleep bt={sleep.BluetoothDeepSleep}s 2.4g={sleep.WirelessDeepSleep}s");
}

static async Task DumpEndpoints(AudioHeadset headset)
{
    if (headset.Speaker is { } s) Console.WriteLine($"   speaker '{s.FriendlyName}' {await EndpointAudio.GetAsync(s.Id)}");
    if (headset.Mic is { } m) Console.WriteLine($"   mic '{m.FriendlyName}' {await EndpointAudio.GetAsync(m.Id)}");
}
