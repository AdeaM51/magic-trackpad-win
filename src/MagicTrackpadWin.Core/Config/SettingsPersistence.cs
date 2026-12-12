using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Logging;

namespace MagicTrackpadWin.Core.Config;

/// <summary>設定の JSON 変換。列挙値は英語名、コメントや末尾カンマも許容（手で編集しても壊れにくい）。</summary>
public static class SettingsSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, Options);

    public static AppSettings Deserialize(string json) =>
        JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();
}

/// <summary>古い形式の設定ファイルを現在の形式へ変換する。</summary>
public static class SettingsMigrator
{
    /// <summary>JSON を最新スキーマに移行する。戻り値は移行メッセージ（なければ空）。</summary>
    public static IReadOnlyList<string> Migrate(JsonObject root)
    {
        var messages = new List<string>();
        int version = root["SchemaVersion"]?.GetValue<int>() ?? 0;
        if (version > AppSettings.CurrentSchemaVersion)
        {
            messages.Add($"設定ファイルの形式（v{version}）が本アプリ（v{AppSettings.CurrentSchemaVersion}）より新しいため、分かる項目だけ読み込みます。");
            return messages;
        }

        if (version < 1)
        {
            // v0（バージョン欄なし）→ v1: 項目構成は同じ。バージョン欄を付与するだけ。
            root["SchemaVersion"] = 1;
            messages.Add("設定ファイルを v1 形式に更新しました。");
        }

        if (version < 2)
        {
            MigrateToV2(root);
            root["SchemaVersion"] = 2;
            messages.Add("設定ファイルを v2 形式に更新しました（ジェスチャごとの担当「Roles」を追加）。");
        }

        if (version < 3)
        {
            MigrateToV3(root);
            root["SchemaVersion"] = 3;
            messages.Add("設定ファイルを v3 形式に更新しました（担当は Windows のタッチパッド設定から自動で決まるようになり、「使わない」は「動作なし」に移しました）。");
        }

        // 将来の移行はここに if (version < 4) { ... } の形で追記する。
        return messages;
    }

    /// <summary>v2 の担当（Roles）の既定値。v1 → v2 の移行で使う（v3 で Roles は廃止）。</summary>
    private static readonly Dictionary<GestureKind, string> V2DefaultRoles = new()
    {
        [GestureKind.OneFingerTap] = "Windows",
        [GestureKind.TwoFingerTap] = "Windows",
        [GestureKind.ThreeFingerTap] = "App",
        [GestureKind.FourFingerTap] = "App",
        [GestureKind.TwoFingerDoubleTap] = "Off",
        [GestureKind.TapToDrag] = "Windows",
        [GestureKind.TwoFingerScroll] = "Windows",
        [GestureKind.TwoFingerPinch] = "Windows",
        [GestureKind.ThreeFingerPinch] = "App",
        [GestureKind.TwoFingerFastSwipe] = "Off",
        [GestureKind.ThreeFingerDrag] = "App",
        [GestureKind.ThreeFingerSwipe] = "Off",
        [GestureKind.FourFingerSwipe] = "Windows",
    };

    /// <summary>
    /// v2 → v3: 担当（Roles）を廃止する。担当は実行時に Windows のタッチパッド設定から決まる。
    /// 「使わない」にしていたジェスチャは、そのジェスチャの「動作なし」に移す（タップ・スワイプは割り当てを「なし」、
    /// スクロール・ドラッグ等は「使う」をオフ、ピンチは方式を「動作なし」）。
    /// 3本指ドラッグの移動速度は、これまで掛けていたポインタ速度を含めた値にし、加速はポインタの加速を引き継ぐ。
    /// 既定値のまま（1.0）だった移動速度は、新しい既定値 1.5 にする（1.0 では、指の動きのわりに移動量が少なかったため）。
    /// </summary>
    private static void MigrateToV3(JsonObject root)
    {
        var roles = Child(root, "Roles", create: false);
        string Role(GestureKind k)
        {
            if (roles is not null)
            {
                foreach (var (key, value) in roles)
                {
                    if (string.Equals(key, k.ToString(), StringComparison.OrdinalIgnoreCase) && value is JsonValue v && v.TryGetValue<string>(out var str))
                    {
                        return str;
                    }
                }
            }

            return V2DefaultRoles[k];
        }

        bool Off(GestureKind k) => string.Equals(Role(k), "Off", StringComparison.OrdinalIgnoreCase);
        JsonObject NoAction() => new() { ["Type"] = "None", ["Keys"] = string.Empty };

        var tap = Child(root, "TapClick")!;
        foreach (var (kind, name) in new[]
                 {
                     (GestureKind.OneFingerTap, "OneFingerTap"), (GestureKind.TwoFingerTap, "TwoFingerTap"), (GestureKind.ThreeFingerTap, "ThreeFingerTap"),
                     (GestureKind.FourFingerTap, "FourFingerTap"), (GestureKind.TwoFingerDoubleTap, "TwoFingerDoubleTap"),
                 })
        {
            if (Off(kind))
            {
                Set(tap, name, NoAction());
            }
        }

        Set(tap, "TapToDrag", !Off(GestureKind.TapToDrag));
        Set(Child(root, "Scroll")!, "Enabled", !Off(GestureKind.TwoFingerScroll));

        var pinch = Child(root, "Pinch")!;
        foreach (var (kind, name) in new[] { (GestureKind.TwoFingerPinch, "TwoFinger"), (GestureKind.ThreeFingerPinch, "ThreeFinger") })
        {
            var p = Child(pinch, name)!;
            Set(p, "Enabled", true);
            if (Off(kind))
            {
                Set(p, "Mode", "Disabled");
            }
        }

        var swipe = Child(root, "Swipe")!;
        Set(swipe, "Enabled", true);
        Set(swipe, "TwoFingerFastSwipe", !Off(GestureKind.TwoFingerFastSwipe));
        foreach (var (kind, prefix) in new[] { (GestureKind.ThreeFingerSwipe, "ThreeFinger"), (GestureKind.FourFingerSwipe, "FourFinger") })
        {
            if (Off(kind))
            {
                foreach (var dir in new[] { "Up", "Down", "Left", "Right" })
                {
                    Set(swipe, prefix + dir, NoAction());
                }
            }
        }

        var drag = Child(root, "ThreeFingerDrag")!;
        Set(drag, "Enabled", !Off(GestureKind.ThreeFingerDrag));
        var pointer = Child(root, "Pointer", create: false);
        double speed = (Number(pointer, "Speed") ?? 1.0) * (Number(drag, "Speed") ?? 1.0);
        Set(drag, "Speed", Math.Abs(speed - 1.0) < 1e-9 ? 1.5 : Math.Round(speed, 2));
        Set(drag, "Acceleration", Number(pointer, "Acceleration") ?? 1.0);

        Remove(root, "Roles");
    }

    /// <summary>名前（大文字小文字を区別しない）で子オブジェクトを探す。なければ作る（create = false なら null）。</summary>
    private static JsonObject? Child(JsonObject parent, string name, bool create = true)
    {
        foreach (var (key, value) in parent)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase) && value is JsonObject obj)
            {
                return obj;
            }
        }

        if (!create)
        {
            return null;
        }

        var created = new JsonObject();
        Remove(parent, name);
        parent[name] = created;
        return created;
    }

    /// <summary>名前（大文字小文字を区別しない）で値を置き換える。</summary>
    private static void Set(JsonObject obj, string name, JsonNode? value)
    {
        Remove(obj, name);
        obj[name] = value;
    }

    private static void Remove(JsonObject obj, string name)
    {
        foreach (var key in obj.Select(kv => kv.Key).Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            obj.Remove(key);
        }
    }

    private static double? Number(JsonObject? obj, string name)
    {
        if (obj is null)
        {
            return null;
        }

        foreach (var (key, value) in obj)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase) && value is JsonValue v && v.TryGetValue<double>(out double d))
            {
                return d;
            }
        }

        return null;
    }

    /// <summary>
    /// v1 → v2: 各機能のオン/オフ（Scroll.Enabled など）と General.ShareGesturesWithWindows から、ジェスチャごとの担当（Roles）を作る。
    /// オフにしていた機能は「使わない」、それ以外は既定（Windows 優先）。役割分担をオフにしていた場合は、Windows 担当の項目を「本アプリ」にする。
    /// </summary>
    private static void MigrateToV2(JsonObject root)
    {
        var roles = new Dictionary<GestureKind, string>(V2DefaultRoles);

        var general = root["General"] as JsonObject;
        if (Bool(general, "ShareGesturesWithWindows") == false)
        {
            foreach (var k in roles.Keys.ToList())
            {
                if (roles[k] == "Windows")
                {
                    roles[k] = "App";
                }
            }
        }

        general?.Remove("ShareGesturesWithWindows");

        void OffIf(bool? enabled, params GestureKind[] kinds)
        {
            if (enabled == false)
            {
                foreach (var k in kinds)
                {
                    roles[k] = "Off";
                }
            }
        }

        var pinch = root["Pinch"] as JsonObject;
        var swipe = root["Swipe"] as JsonObject;
        OffIf(Bool(root["Scroll"] as JsonObject, "Enabled"), GestureKind.TwoFingerScroll);
        OffIf(Bool(pinch?["TwoFinger"] as JsonObject, "Enabled"), GestureKind.TwoFingerPinch);
        OffIf(Bool(pinch?["ThreeFinger"] as JsonObject, "Enabled"), GestureKind.ThreeFingerPinch);
        OffIf(Bool(root["ThreeFingerDrag"] as JsonObject, "Enabled"), GestureKind.ThreeFingerDrag);
        OffIf(Bool(swipe, "Enabled"), GestureKind.ThreeFingerSwipe, GestureKind.FourFingerSwipe);
        OffIf(Bool(root["TapClick"] as JsonObject, "TapToClick"), GestureKind.OneFingerTap, GestureKind.TwoFingerTap, GestureKind.ThreeFingerTap, GestureKind.FourFingerTap);

        var obj = new JsonObject();
        foreach (var (k, v) in roles)
        {
            obj[k.ToString()] = v;
        }

        root["Roles"] = obj;
    }

    private static bool? Bool(JsonObject? obj, string name)
    {
        if (obj is null)
        {
            return null;
        }

        foreach (var (key, value) in obj)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase) && value is JsonValue v && v.TryGetValue<bool>(out bool b))
            {
                return b;
            }
        }

        return null;
    }
}

/// <summary>設定値の範囲補正と整合性チェック。[Range] 属性を見て自動で補正する。</summary>
public static class SettingsValidator
{
    public static IReadOnlyList<string> Normalize(AppSettings settings)
    {
        var warnings = new List<string>();
        NormalizeObject(settings, settings.GetType().Name, warnings, depth: 0);

        settings.AppProfiles ??= new List<AppProfile>();
        settings.AppProfiles.RemoveAll(p => p is null);
        foreach (var profile in settings.AppProfiles)
        {
            if (profile.Enabled && profile.ProcessNameList.Count == 0)
            {
                warnings.Add($"「アプリ別」の「{profile.Name}」に、対象のアプリが入っていません。");
            }
        }

        CheckKeys(settings, warnings);
        return warnings;
    }

    private static void NormalizeObject(object target, string path, List<string> warnings, int depth)
    {
        if (depth > 6)
        {
            return;
        }

        foreach (var prop in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead || !prop.CanWrite || prop.GetIndexParameters().Length > 0)
            {
                continue;
            }

            var value = prop.GetValue(target);
            var range = prop.GetCustomAttribute<RangeAttribute>();
            var type = prop.PropertyType;

            if (type == typeof(double) && value is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    var fallback = GetDefault(target, prop);
                    prop.SetValue(target, fallback);
                    warnings.Add($"{path}.{prop.Name} が数値でないため既定値に戻しました。");
                }
                else if (range is not null)
                {
                    double min = Convert.ToDouble(range.Minimum, System.Globalization.CultureInfo.InvariantCulture);
                    double max = Convert.ToDouble(range.Maximum, System.Globalization.CultureInfo.InvariantCulture);
                    double clamped = Math.Clamp(d, min, max);
                    if (clamped != d)
                    {
                        prop.SetValue(target, clamped);
                        warnings.Add($"{path}.{prop.Name} = {d} は範囲外のため {clamped} に補正しました（{min}〜{max}）。");
                    }
                }
            }
            else if (type == typeof(int) && value is int i && range is not null)
            {
                int min = Convert.ToInt32(range.Minimum, System.Globalization.CultureInfo.InvariantCulture);
                int max = Convert.ToInt32(range.Maximum, System.Globalization.CultureInfo.InvariantCulture);
                int clamped = Math.Clamp(i, min, max);
                if (clamped != i)
                {
                    prop.SetValue(target, clamped);
                    warnings.Add($"{path}.{prop.Name} = {i} は範囲外のため {clamped} に補正しました（{min}〜{max}）。");
                }
            }
            else if (type.IsEnum && value is not null && !Enum.IsDefined(type, value))
            {
                prop.SetValue(target, GetDefault(target, prop));
                warnings.Add($"{path}.{prop.Name} の値が不正なため既定値に戻しました。");
            }
            else if (type == typeof(string) && value is null)
            {
                prop.SetValue(target, string.Empty);
            }
            else if (type.IsClass && type != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(type))
            {
                if (value is null)
                {
                    var created = Activator.CreateInstance(type);
                    prop.SetValue(target, created);
                    warnings.Add($"{path}.{prop.Name} が空だったため既定値を入れました。");
                }
                else
                {
                    NormalizeObject(value, $"{path}.{prop.Name}", warnings, depth + 1);
                }
            }
            else if (value is IEnumerable list && type != typeof(string))
            {
                int index = 0;
                foreach (var item in list)
                {
                    if (item is not null && item.GetType().IsClass && item is not string)
                    {
                        NormalizeObject(item, $"{path}.{prop.Name}[{index}]", warnings, depth + 1);
                    }

                    index++;
                }
            }
        }
    }

    private static object? GetDefault(object target, PropertyInfo prop)
    {
        var fresh = Activator.CreateInstance(target.GetType());
        return fresh is null ? null : prop.GetValue(fresh);
    }

    private static void CheckKeys(AppSettings s, List<string> warnings)
    {
        void CheckBinding(string name, ActionBinding b)
        {
            if (b.Type == ActionType.KeyChord && !KeyChord.TryParse(b.Keys, out _, out var error))
            {
                warnings.Add($"{name} のキー「{b.Keys}」を解釈できません: {error}");
            }
        }

        void CheckPinch(string name, PinchGestureSettings p)
        {
            if (p.Mode != ZoomMode.CustomKeys)
            {
                return;
            }

            if (!KeyChord.TryParse(p.ZoomInKeys, out _, out var e1))
            {
                warnings.Add($"{name} のズームイン用キー「{p.ZoomInKeys}」を解釈できません: {e1}");
            }

            if (!KeyChord.TryParse(p.ZoomOutKeys, out _, out var e2))
            {
                warnings.Add($"{name} のズームアウト用キー「{p.ZoomOutKeys}」を解釈できません: {e2}");
            }
        }

        CheckBinding("1本指タップ", s.TapClick.OneFingerTap);
        CheckBinding("2本指タップ", s.TapClick.TwoFingerTap);
        CheckBinding("3本指タップ", s.TapClick.ThreeFingerTap);
        CheckBinding("4本指タップ", s.TapClick.FourFingerTap);
        CheckBinding("2本指ダブルタップ", s.TapClick.TwoFingerDoubleTap);
        CheckBinding("2本指で払う（左）", s.Swipe.TwoFingerLeft);
        CheckBinding("2本指で払う（右）", s.Swipe.TwoFingerRight);

        foreach (var (name, hex) in new[]
                 {
                     ("強さ: 軽い", s.ClickFeel.LightReportHex), ("強さ: 中くらい", s.ClickFeel.MediumReportHex),
                     ("強さ: 硬い", s.ClickFeel.FirmReportHex), ("サイレント: オン", s.ClickFeel.SilentOnReportHex),
                     ("サイレント: オフ", s.ClickFeel.SilentOffReportHex),
                 })
        {
            if (!HexBytes.TryParse(hex, out _, out var hexError))
            {
                warnings.Add($"クリックの感触「{name}」の送る内容を読み取れません（送りません）: {hexError}");
            }
        }

        foreach (var fingers in new[] { 3, 4 })
        {
            foreach (var dir in Enum.GetValues<SwipeDirection>())
            {
                CheckBinding($"{fingers}本指スワイプ({JapaneseEnumConverter.GetLabel(dir)})", s.Swipe.Get(fingers, dir));
            }
        }

        CheckPinch("2本指ピンチ", s.Pinch.TwoFinger);
        CheckPinch("3本指ピンチ", s.Pinch.ThreeFinger);
        foreach (var p in s.AppProfiles)
        {
            if (p.OverrideTwoFingerPinch)
            {
                CheckPinch($"「アプリ別」の「{p.Name}」の2本指ピンチ", p.TwoFingerPinch);
            }

            if (p.OverrideThreeFingerPinch)
            {
                CheckPinch($"「アプリ別」の「{p.Name}」の3本指ピンチ", p.ThreeFingerPinch);
            }
        }
    }
}

public enum SettingsSource
{
    Defaults,
    File,
    RecoveredFromCorruptFile,
}

public sealed record SettingsLoadResult(AppSettings Settings, IReadOnlyList<string> Messages, SettingsSource Source);

/// <summary>設定ファイルの読み書き。保存は一時ファイル経由で行い、途中で落ちても壊れないようにする。</summary>
public sealed class SettingsStore
{
    private const string Category = "Settings";
    private readonly ILog _log;

    public SettingsStore(string path, ILog log)
    {
        FilePath = path;
        _log = log;
    }

    public string FilePath { get; }

    public SettingsLoadResult Load()
    {
        var messages = new List<string>();
        if (!File.Exists(FilePath))
        {
            var defaults = new AppSettings();
            messages.Add("設定ファイルがないため既定値で作成しました。");
            TrySave(defaults, messages);
            return new SettingsLoadResult(defaults, messages, SettingsSource.Defaults);
        }

        try
        {
            var text = File.ReadAllText(FilePath, Encoding.UTF8);
            var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (node is not JsonObject root)
            {
                throw new JsonException("ルートがオブジェクトではありません。");
            }

            messages.AddRange(SettingsMigrator.Migrate(root));
            var settings = root.Deserialize<AppSettings>(SettingsSerializer.Options) ?? new AppSettings();
            messages.AddRange(SettingsValidator.Normalize(settings));
            return new SettingsLoadResult(settings, messages, SettingsSource.File);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException or FormatException)
        {
            var backup = FilePath + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Copy(FilePath, backup, overwrite: true);
                messages.Add($"設定ファイルが壊れていたため既定値で起動しました。元のファイルは {Path.GetFileName(backup)} に退避しました。");
            }
            catch (IOException copyEx)
            {
                _log.Warn(Category, "壊れた設定ファイルの退避に失敗しました。", copyEx);
                messages.Add("設定ファイルが壊れていたため既定値で起動しました。");
            }

            _log.Warn(Category, "設定ファイルの読み込みに失敗しました。", ex);
            var defaults = new AppSettings();
            TrySave(defaults, messages);
            return new SettingsLoadResult(defaults, messages, SettingsSource.RecoveredFromCorruptFile);
        }
        catch (IOException ex)
        {
            _log.Error(Category, "設定ファイルを読めませんでした。", ex);
            messages.Add($"設定ファイルを読めなかったため既定値で起動しました（{ex.Message}）。");
            return new SettingsLoadResult(new AppSettings(), messages, SettingsSource.Defaults);
        }
        catch (UnauthorizedAccessException ex)
        {
            _log.Error(Category, "設定ファイルへのアクセスが拒否されました。", ex);
            messages.Add("設定ファイルへのアクセスが拒否されたため既定値で起動しました。");
            return new SettingsLoadResult(new AppSettings(), messages, SettingsSource.Defaults);
        }
    }

    /// <summary>保存する。失敗時は例外（呼び出し側で日本語メッセージを表示する）。</summary>
    public void Save(AppSettings settings)
    {
        SettingsValidator.Normalize(settings);
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, SettingsSerializer.Serialize(settings), new UTF8Encoding(false));
        if (File.Exists(FilePath))
        {
            File.Replace(temp, FilePath, destinationBackupFileName: FilePath + ".bak", ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temp, FilePath);
        }
    }

    private void TrySave(AppSettings settings, List<string> messages)
    {
        try
        {
            Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn(Category, "既定の設定ファイルを書き出せませんでした。", ex);
            messages.Add($"設定ファイルを保存できませんでした（{ex.Message}）。");
        }
    }
}

/// <summary>前面アプリに応じた設定（アプリ別プロファイル）の解決。</summary>
public static class ProfileResolver
{
    public static IReadOnlyList<string> SplitProcessNames(string? list) =>
        string.IsNullOrWhiteSpace(list)
            ? Array.Empty<string>()
            : list.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(NormalizeProcessName)
                .Where(n => n.Length > 0)
                .ToArray();

    public static string NormalizeProcessName(string name)
    {
        var n = name.Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            n = n[..^4];
        }

        return n.ToLowerInvariant();
    }

    public static AppProfile? FindProfile(AppSettings settings, string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return null;
        }

        var normalized = NormalizeProcessName(processName);
        return settings.AppProfiles.FirstOrDefault(p => p.Enabled && p.ProcessNameList.Contains(normalized));
    }

    /// <summary>指の本数と前面アプリから、実際に使うピンチ設定を決める。</summary>
    public static PinchGestureSettings ResolvePinch(AppSettings settings, int fingers, string? processName)
    {
        var profile = FindProfile(settings, processName);
        if (fingers == 2)
        {
            return profile is { OverrideTwoFingerPinch: true } ? profile.TwoFingerPinch : settings.Pinch.TwoFinger;
        }

        return profile is { OverrideThreeFingerPinch: true } ? profile.ThreeFingerPinch : settings.Pinch.ThreeFinger;
    }
}
