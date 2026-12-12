using System.Text.Json.Nodes;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Connection;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mtpw-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Serialize_RoundTripsAllSections()
    {
        var s = new AppSettings();
        s.Pointer.Speed = 1.7;
        s.Scroll.NaturalScrolling = false;
        s.Pinch.ThreeFinger.Mode = ZoomMode.ScreenMagnification;
        s.Swipe.ThreeFingerUp = new ActionBinding(ActionType.KeyChord, "Ctrl+Up");
        s.AppProfiles.Add(new AppProfile { Name = "地図", ProcessNames = "maps", OverrideTwoFingerPinch = true });
        var json = SettingsSerializer.Serialize(s);
        Assert.Contains("\"ScreenMagnification\"", json, StringComparison.Ordinal);
        Assert.Contains("地図", json, StringComparison.Ordinal);
        var back = SettingsSerializer.Deserialize(json);
        Assert.Equal(1.7, back.Pointer.Speed);
        Assert.False(back.Scroll.NaturalScrolling);
        Assert.Equal(ZoomMode.ScreenMagnification, back.Pinch.ThreeFinger.Mode);
        Assert.Equal("Ctrl+Up", back.Swipe.ThreeFingerUp.Keys);
        Assert.Equal("地図", Assert.Single(back.AppProfiles).Name);
    }

    [Fact]
    public void Deserialize_MissingSectionsUseDefaults()
    {
        var s = SettingsSerializer.Deserialize("{ \"Pointer\": { \"Speed\": 2 } }");
        Assert.Equal(2, s.Pointer.Speed);
        Assert.True(s.Scroll.Enabled);
        Assert.Equal(ZoomMode.CtrlWheel, s.Pinch.TwoFinger.Mode);
    }

    [Fact]
    public void Deserialize_AllowsCommentsAndTrailingCommas()
    {
        var s = SettingsSerializer.Deserialize("{ // コメント\n \"Pointer\": { \"Speed\": 1.5, }, }");
        Assert.Equal(1.5, s.Pointer.Speed);
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeValues()
    {
        var s = new AppSettings();
        s.Pointer.Speed = 100;
        s.TapClick.TapMaxDurationMs = -5;
        s.Pinch.TwoFinger.Sensitivity = double.NaN;
        var warnings = SettingsValidator.Normalize(s);
        Assert.Equal(5.0, s.Pointer.Speed);
        Assert.Equal(50, s.TapClick.TapMaxDurationMs);
        Assert.Equal(1.0, s.Pinch.TwoFinger.Sensitivity);
        Assert.Equal(3, warnings.Count);
    }

    [Fact]
    public void Normalize_ReplacesNullSections()
    {
        var s = new AppSettings { Scroll = null!, Swipe = null! };
        SettingsValidator.Normalize(s);
        Assert.NotNull(s.Scroll);
        Assert.NotNull(s.Swipe.ThreeFingerUp);
    }

    [Fact]
    public void Normalize_WarnsAboutInvalidKeys()
    {
        var s = new AppSettings();
        s.Swipe.ThreeFingerUp = new ActionBinding(ActionType.KeyChord, "Ctrl+Nope");
        var warnings = SettingsValidator.Normalize(s);
        Assert.Contains(warnings, w => w.Contains("Ctrl+Nope", StringComparison.Ordinal));
    }

    [Fact]
    public void Store_CreatesDefaultsWhenMissing()
    {
        var store = new SettingsStore(SettingsPath, NullLog.Instance);
        var result = store.Load();
        Assert.Equal(SettingsSource.Defaults, result.Source);
        Assert.True(File.Exists(SettingsPath));
    }

    [Fact]
    public void Store_SaveAndLoad()
    {
        var store = new SettingsStore(SettingsPath, NullLog.Instance);
        var s = new AppSettings();
        s.Scroll.Speed = 2.5;
        store.Save(s);
        s.Scroll.Speed = 3.0;
        store.Save(s);
        var loaded = store.Load();
        Assert.Equal(SettingsSource.File, loaded.Source);
        Assert.Equal(3.0, loaded.Settings.Scroll.Speed);
        Assert.True(File.Exists(SettingsPath + ".bak"));
    }

    [Fact]
    public void Store_RecoversFromCorruptFileAndKeepsBackup()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ これは JSON ではない");
        var store = new SettingsStore(SettingsPath, NullLog.Instance);
        var result = store.Load();
        Assert.Equal(SettingsSource.RecoveredFromCorruptFile, result.Source);
        Assert.Single(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
        Assert.Equal(new AppSettings().Pointer.Speed, result.Settings.Pointer.Speed);
    }

    [Fact]
    public void Store_InvalidEnumValueFallsBackToDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ \"Pinch\": { \"TwoFinger\": { \"Mode\": \"WarpDrive\" } } }");
        var result = new SettingsStore(SettingsPath, NullLog.Instance).Load();
        Assert.Equal(SettingsSource.RecoveredFromCorruptFile, result.Source);
    }

    [Fact]
    public void Migrator_AddsSchemaVersion()
    {
        var root = new JsonObject { ["Pointer"] = new JsonObject { ["Speed"] = 1.2 } };
        var messages = SettingsMigrator.Migrate(root);
        Assert.Equal(AppSettings.CurrentSchemaVersion, root["SchemaVersion"]!.GetValue<int>());
        Assert.NotEmpty(messages);
    }

    [Fact]
    public void Migrator_NewerVersionIsKeptWithWarning()
    {
        var root = new JsonObject { ["SchemaVersion"] = 99 };
        var messages = SettingsMigrator.Migrate(root);
        Assert.Equal(99, root["SchemaVersion"]!.GetValue<int>());
        Assert.Single(messages);
    }

    [Fact]
    public void Clone_IsDeep()
    {
        var s = new AppSettings();
        var c = s.Clone();
        c.Pinch.TwoFinger.Sensitivity = 3;
        Assert.Equal(1.0, s.Pinch.TwoFinger.Sensitivity);
    }

    [Theory]
    [InlineData("Chrome.EXE", "chrome")]
    [InlineData(" msedge ", "msedge")]
    public void ProfileResolver_NormalizesProcessNames(string input, string expected) =>
        Assert.Equal(expected, ProfileResolver.NormalizeProcessName(input));

    [Fact]
    public void ProfileResolver_IgnoresDisabledProfiles()
    {
        var s = new AppSettings();
        s.AppProfiles.Add(new AppProfile { Enabled = false, ProcessNames = "chrome", OverrideTwoFingerPinch = true, TwoFingerPinch = new PinchGestureSettings { Mode = ZoomMode.TouchPinch } });
        Assert.Equal(ZoomMode.CtrlWheel, ProfileResolver.ResolvePinch(s, 2, "chrome").Mode);
    }

    [Fact]
    public void ProfileResolver_ThreeFingerOverride()
    {
        var s = new AppSettings();
        s.AppProfiles.Add(new AppProfile { ProcessNames = "maps", OverrideThreeFingerPinch = true, ThreeFingerPinch = new PinchGestureSettings { Mode = ZoomMode.TouchPinch } });
        Assert.Equal(ZoomMode.TouchPinch, ProfileResolver.ResolvePinch(s, 3, "Maps").Mode);
        Assert.Equal(ZoomMode.CtrlWheel, ProfileResolver.ResolvePinch(s, 2, "Maps").Mode);
    }

    [Fact]
    public void JapaneseEnumConverter_UsesDescriptions()
    {
        Assert.Equal("左ボタン", JapaneseEnumConverter.GetLabel(MouseButtonKind.Left));
        var conv = new JapaneseEnumConverter(typeof(ZoomMode));
        var label = JapaneseEnumConverter.GetLabel(ZoomMode.TouchPinch);
        Assert.Equal(ZoomMode.TouchPinch, conv.ConvertFrom(null, null, label));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}

public class ConnectionStateMachineTests
{
    private static ConnectionStateMachine NewMachine() => new(new ConnectionPolicy(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(2), true));

    private static T Single<T>(IReadOnlyList<ConnectionCommand> commands)
        where T : ConnectionCommand => Assert.Single(commands.OfType<T>());

    private static ConnectionStateMachine Connected()
    {
        var m = NewMachine();
        m.Handle(new ConnectionEvent.Start());
        m.Handle(new ConnectionEvent.DeviceFound("p", "d"));
        m.Handle(new ConnectionEvent.OpenSucceeded());
        m.Handle(new ConnectionEvent.InitSucceeded());
        return m;
    }

    [Fact]
    public void HappyPath_ReachesActiveAndStartsReading()
    {
        var m = NewMachine();
        Single<ConnectionCommand.Scan>(m.Handle(new ConnectionEvent.Start()));
        Assert.Equal(ConnectionState.Searching, m.State);
        Assert.Equal("p", Single<ConnectionCommand.Open>(m.Handle(new ConnectionEvent.DeviceFound("p", "d"))).Path);
        Single<ConnectionCommand.EnableMultitouch>(m.Handle(new ConnectionEvent.OpenSucceeded()));
        Single<ConnectionCommand.StartReading>(m.Handle(new ConnectionEvent.InitSucceeded()));
        Assert.Equal(ConnectionState.Active, m.State);
        Assert.True(m.MultitouchConfirmed);
    }

    [Fact]
    public void InitFailure_StillReadsButMarksUnconfirmed()
    {
        var m = NewMachine();
        m.Handle(new ConnectionEvent.Start());
        m.Handle(new ConnectionEvent.DeviceFound("p", "d"));
        m.Handle(new ConnectionEvent.OpenSucceeded());
        Single<ConnectionCommand.StartReading>(m.Handle(new ConnectionEvent.InitFailed("x")));
        Assert.Equal(ConnectionState.Active, m.State);
        Assert.False(m.MultitouchConfirmed);
        Assert.Equal("x", m.LastError);
    }

    [Fact]
    public void NotFound_BacksOffExponentiallyWithCap()
    {
        var m = NewMachine();
        m.Handle(new ConnectionEvent.Start());
        var delays = new List<double>();
        for (int i = 0; i < 6; i++)
        {
            var cmds = m.Handle(new ConnectionEvent.DeviceNotFound());
            delays.Add(Single<ConnectionCommand.ScheduleRetry>(cmds).Delay.TotalSeconds);
            Assert.Equal(ConnectionState.WaitingRetry, m.State);
            Single<ConnectionCommand.Scan>(m.Handle(new ConnectionEvent.RetryElapsed()));
        }

        Assert.Equal([1, 2, 4, 8, 8, 8], delays);
    }

    [Fact]
    public void DeviceArrival_DuringWait_ScansImmediatelyAndResetsBackoff()
    {
        var m = NewMachine();
        m.Handle(new ConnectionEvent.Start());
        m.Handle(new ConnectionEvent.DeviceNotFound());
        m.Handle(new ConnectionEvent.RetryElapsed());
        m.Handle(new ConnectionEvent.DeviceNotFound());
        var cmds = m.Handle(new ConnectionEvent.DeviceArrived());
        Single<ConnectionCommand.CancelRetry>(cmds);
        Single<ConnectionCommand.Scan>(cmds);
        Assert.Equal(0, m.FailureCount);
    }

    [Fact]
    public void ReadFailure_ClosesAndRetriesQuickly()
    {
        var m = Connected();
        var cmds = m.Handle(new ConnectionEvent.ReadFailed("切断"));
        Single<ConnectionCommand.Close>(cmds);
        Assert.Equal(1, Single<ConnectionCommand.ScheduleRetry>(cmds).Delay.TotalSeconds);
        Assert.Equal(ConnectionState.WaitingRetry, m.State);
    }

    [Fact]
    public void BluetoothDropAndReconnect_FullCycle()
    {
        var m = Connected();
        m.Handle(new ConnectionEvent.DeviceRemoved());
        Assert.Equal(ConnectionState.WaitingRetry, m.State);
        Single<ConnectionCommand.Scan>(m.Handle(new ConnectionEvent.DeviceArrived()));
        m.Handle(new ConnectionEvent.DeviceFound("p2", "d"));
        m.Handle(new ConnectionEvent.OpenSucceeded());
        Single<ConnectionCommand.StartReading>(m.Handle(new ConnectionEvent.InitSucceeded()));
        Assert.Equal(ConnectionState.Active, m.State);
        Assert.Equal("p2", m.DevicePath);
    }

    [Fact]
    public void SuspendResume_ClosesThenReinitializesAfterDelay()
    {
        var m = Connected();
        var suspend = m.Handle(new ConnectionEvent.SystemSuspending());
        Single<ConnectionCommand.Close>(suspend);
        Assert.Equal(ConnectionState.Suspended, m.State);
        Assert.Empty(m.Handle(new ConnectionEvent.RetryElapsed()));
        var resume = m.Handle(new ConnectionEvent.SystemResumed());
        Assert.Equal(2, Single<ConnectionCommand.ScheduleRetry>(resume).Delay.TotalSeconds);
        Single<ConnectionCommand.Scan>(m.Handle(new ConnectionEvent.RetryElapsed()));
    }

    [Fact]
    public void ResumeWithoutSuspend_StillReinitializes()
    {
        var m = Connected();
        var cmds = m.Handle(new ConnectionEvent.SystemResumed());
        Single<ConnectionCommand.Close>(cmds);
        Single<ConnectionCommand.ScheduleRetry>(cmds);
    }

    [Fact]
    public void ModeLost_ReenablesWithoutRestartingRead()
    {
        var m = Connected();
        Single<ConnectionCommand.EnableMultitouch>(m.Handle(new ConnectionEvent.ModeLost()));
        Assert.Equal(ConnectionState.Initializing, m.State);
        var cmds = m.Handle(new ConnectionEvent.InitSucceeded());
        Assert.Empty(cmds.OfType<ConnectionCommand.StartReading>());
        Assert.Equal(ConnectionState.Active, m.State);
    }

    [Fact]
    public void Stop_FromAnyState_ClosesAndCancels()
    {
        var m = Connected();
        var cmds = m.Handle(new ConnectionEvent.Stop());
        Single<ConnectionCommand.Close>(cmds);
        Single<ConnectionCommand.CancelRetry>(cmds);
        Assert.Equal(ConnectionState.Stopped, m.State);
        Assert.Empty(m.Handle(new ConnectionEvent.DeviceArrived()));
    }

    [Fact]
    public void ManualReconnect_Rescans()
    {
        var m = Connected();
        var cmds = m.Handle(new ConnectionEvent.ManualReconnect());
        Single<ConnectionCommand.Close>(cmds);
        Single<ConnectionCommand.Scan>(cmds);
    }

    [Fact]
    public void AutoReconnectOff_DoesNotScheduleRetry()
    {
        var m = new ConnectionStateMachine(ConnectionPolicy.Default with { AutoReconnect = false });
        m.Handle(new ConnectionEvent.Start());
        Assert.Empty(m.Handle(new ConnectionEvent.DeviceNotFound()).OfType<ConnectionCommand.ScheduleRetry>());
    }

    [Fact]
    public void StateChangedEventFires()
    {
        var m = NewMachine();
        var changes = new List<(ConnectionState, ConnectionState)>();
        m.StateChanged += (a, b) => changes.Add((a, b));
        m.Handle(new ConnectionEvent.Start());
        Assert.Equal((ConnectionState.Stopped, ConnectionState.Searching), Assert.Single(changes));
    }

    [Fact]
    public void SleepGapDetector_DetectsLongGap()
    {
        var d = new SleepGapDetector(TimeSpan.FromSeconds(10));
        var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.False(d.Observe(t));
        Assert.False(d.Observe(t.AddSeconds(2)));
        Assert.True(d.Observe(t.AddSeconds(60)));
        Assert.False(d.Observe(t.AddSeconds(62)));
    }

    [Fact]
    public void PtpUpgradeChecker_NeverChecksUnlessActiveOnHidDirect()
    {
        var c = new PtpUpgradeChecker(TimeSpan.FromSeconds(10));
        c.RequestCheck();
        Assert.False(c.ShouldCheck(activeOnHidDirect: false, 0));
        Assert.False(c.ShouldCheck(activeOnHidDirect: false, 60_000));
    }

    [Fact]
    public void PtpUpgradeChecker_ChecksOnEntryThenAtInterval()
    {
        var c = new PtpUpgradeChecker(TimeSpan.FromSeconds(10));
        Assert.True(c.ShouldCheck(true, 1_000));    // 旧方式で接続した直後
        Assert.False(c.ShouldCheck(true, 3_000));
        Assert.False(c.ShouldCheck(true, 10_999));
        Assert.True(c.ShouldCheck(true, 11_000));   // 10 秒後
        Assert.False(c.ShouldCheck(true, 13_000));
    }

    [Fact]
    public void PtpUpgradeChecker_RequestChecksImmediatelyOnce()
    {
        var c = new PtpUpgradeChecker(TimeSpan.FromSeconds(10));
        Assert.True(c.ShouldCheck(true, 0));
        c.RequestCheck();                            // 入口の追加通知
        Assert.True(c.ShouldCheck(true, 500));
        Assert.False(c.ShouldCheck(true, 1_000));    // 要求は1回で消える
    }

    [Fact]
    public void PtpUpgradeChecker_LeavingHidDirectResetsSchedule()
    {
        var c = new PtpUpgradeChecker(TimeSpan.FromSeconds(10));
        Assert.True(c.ShouldCheck(true, 0));
        c.RequestCheck();
        Assert.False(c.ShouldCheck(false, 1_000));   // PTP に切り替わった（要求も消える）
        Assert.True(c.ShouldCheck(true, 2_000));     // 再び旧方式になったらすぐ確かめる
        Assert.False(c.ShouldCheck(true, 2_500));
    }
}

public class LoggingTests
{
    [Fact]
    public void RingBuffer_KeepsLatestInOrder()
    {
        var rb = new RingBuffer<int>(3);
        for (int i = 1; i <= 5; i++)
        {
            rb.Add(i);
        }

        Assert.Equal([3, 4, 5], rb.Snapshot());
        Assert.Equal(5, rb.TotalAdded);
    }

    [Fact]
    public void CompositeLog_FiltersByLevel()
    {
        var mem = new MemoryLog(10);
        var log = new CompositeLog(mem) { MinimumLevel = LogLevel.Warning };
        log.Info("t", "info");
        log.Warn("t", "warn");
        Assert.Equal("warn", Assert.Single(mem.Entries.Snapshot()).Message);
    }

    [Fact]
    public void FileLog_WritesDailyFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mtpw-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var log = new FileLog(dir))
            {
                log.Info("テスト", "日本語のログ");
            }

            var file = Assert.Single(Directory.GetFiles(dir, "app-*.log"));
            Assert.Contains("日本語のログ", File.ReadAllText(file), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
