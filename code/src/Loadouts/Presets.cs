using System.Text.Json;
using System.Text.Json.Serialization;

namespace CampaignCustomization.Loadouts;

/// <summary>
/// Shares JSON settings across presets, draft snapshots and campaign rule payloads.
/// 프리셋과 초안 스냅샷 및 캠페인 규칙 데이터에 같은 JSON 설정을 사용합니다.
/// </summary>
public static class ConfigJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Options) ?? throw new InvalidDataException("Empty JSON");

    public static StartConfig Clone(StartConfig c) => Read<StartConfig>(Write(c));

    // The resource prefix follows the project's LogicalName, independent of the source folder.
    // 리소스 접두사는 소스 폴더와 무관하며 프로젝트에 지정된 LogicalName을 따릅니다.
    internal static T ReadResource<T>(string fileName)
    {
        string name = "CampaignCustomization." + fileName;
        using var stream = typeof(ConfigJson).Assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return Read<T>(reader.ReadToEnd());
    }

    /// <summary>
    /// Checks schema and key names before deserialization can silently discard unknown fields.
    /// 역직렬화 시 알 수 없는 필드가 조용히 사라지지 않도록 스키마와 키 이름을 먼저 확인합니다.
    /// </summary>
    public static StartConfig Import(string text)
    {
        using var doc = JsonDocument.Parse(text);
        RejectDuplicateKeys(doc.RootElement);
        if (!doc.RootElement.TryGetProperty(nameof(StartConfig.SchemaVersion), out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema != StartConfig.CurrentSchema)
            throw new InvalidDataException($"지원하지 않는 프리셋 버전 {version} · 필요 {StartConfig.CurrentSchema}, 원본 유지 / Unsupported preset version {version} · expected {StartConfig.CurrentSchema}, file preserved");
        CheckKeys(doc.RootElement, typeof(StartConfig));
        return doc.RootElement.Deserialize<StartConfig>(Options) ?? throw new InvalidDataException("Empty JSON");
    }

    private static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate key: " + property.Name);
                RejectDuplicateKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var value in element.EnumerateArray())
                RejectDuplicateKeys(value);
    }

    // The duplicate pass also covers nested dictionaries. Here, validate only model property names.
    // 중복 검사는 중첩된 사전까지 포함합니다. 여기서는 모델의 속성 이름만 검사합니다.
    private static readonly Dictionary<Type, Dictionary<string, Type>> ModelFields = BuildModelFields();

    private static Dictionary<Type, Dictionary<string, Type>> BuildModelFields()
    {
        var result = new Dictionary<Type, Dictionary<string, Type>>();
        foreach (var model in new[] { typeof(StartConfig), typeof(DifficultyOverrides), typeof(ItemOptions),
            typeof(LeaderOptions), typeof(ResourceOption), typeof(CampaignLimits), typeof(NumericEdit) })
        {
            var fields = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in model.GetProperties())
                if (property.CanWrite) fields.Add(property.Name, property.PropertyType);
            result.Add(model, fields);
        }
        return result;
    }

    private static void CheckKeys(JsonElement element, Type type)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        var fields = ModelFields[type];
        foreach (var field in element.EnumerateObject())
        {
            if (!fields.TryGetValue(field.Name, out var fieldType))
                throw new InvalidDataException("Unknown or duplicate setting: " + field.Name);
            if (field.Value.ValueKind != JsonValueKind.Object) continue;

            if (ModelFields.ContainsKey(fieldType))
                CheckKeys(field.Value, fieldType);
            else if (fieldType == typeof(Dictionary<string, ResourceOption>) ||
                     fieldType == typeof(Dictionary<string, NumericEdit>))
            {
                var valueType = fieldType.GetGenericArguments()[1];
                foreach (var entry in field.Value.EnumerateObject())
                    CheckKeys(entry.Value, valueType);
            }
        }
    }
}

/// <summary>
/// Manages named profiles separately from campaign saves and exported copies.
/// 이름을 붙인 프리셋을 캠페인 저장 파일 및 내보낸 사본과 분리해 관리합니다.
/// </summary>
public sealed class PresetStore
{
    private const int MaxNameLength = 80;
    public string Folder { get; }
    private string PresetDirectory => Path.Combine(Folder, "presets");
    internal string ExportDirectory => Path.Combine(Folder, "exports");

    // Automatic records stay outside the preset folder, so they never appear in the preset list.
    // 자동 보관 파일은 프리셋 폴더 밖에 두어 프리셋 목록에 나타나지 않게 합니다.
    internal const string DraftRecord = "last-draft", StartedRecord = "last-started";
    private string RecordPath(string record) => Path.Combine(Folder, record + ".json");

    public PresetStore(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(PresetDirectory);
        Directory.CreateDirectory(ExportDirectory);
    }

    internal void SaveRecord(string record, StartConfig config) => AtomicWrite(RecordPath(record), ConfigJson.Write(config));

    internal DateTime? RecordTime(string record) =>
        File.Exists(RecordPath(record)) ? File.GetLastWriteTime(RecordPath(record)) : null;

    internal StartConfig LoadRecord(string record, Action<string> skipped) => Read(RecordPath(record), skipped);

    internal bool Exists(string name) => File.Exists(PresetPath(name));

    internal string[] ExportedNames() => List(ExportDirectory);

    // Copy the file as it is. Settings that this game lacks are skipped on loading and stay in the file.
    // 파일을 그대로 복사합니다. 현재 게임에 없는 설정은 불러올 때 제외하며 파일에는 남습니다.
    internal void Import(string name)
    {
        string text = File.ReadAllText(ExportPath(name));
        try { ConfigJson.Import(text); }
        catch (JsonException error)
        {
            throw new InvalidDataException(GameTerms.Text("프리셋 파일을 읽을 수 없습니다. 파일이 손상되었거나 프리셋이 아닙니다.",
                "This file cannot be read. It is damaged or is not a preset."), error);
        }
        AtomicWrite(PresetPath(name), text);
    }

    public void Save(string name, StartConfig config)
    {
        Catalog.Validate(config);
        var copy = ConfigJson.Clone(config);
        copy.Name = name;
        AtomicWrite(PresetPath(name), ConfigJson.Write(copy));
    }

    public StartConfig Load(string name) => Load(name, null);

    internal StartConfig Load(string name, Action<string> skipped)
    {
        var config = Read(PresetPath(name), skipped);
        // A copied or renamed file must not save over the preset named inside it.
        // 복사하거나 이름을 바꾼 파일이 내부에 기록된 이름의 프리셋을 덮어쓰지 않도록 파일명을 따릅니다.
        config.Name = name;
        return config;
    }

    private static StartConfig Read(string path, Action<string> skipped)
    {
        var config = ConfigJson.Import(File.ReadAllText(path));
        if (skipped != null) Catalog.RestoreContent(config, skipped);
        Catalog.ValidateContent(config);
        return config;
    }

    public string[] Names() => List(PresetDirectory);

    private static string[] List(string directory) => Directory.GetFiles(directory, "*.json")
        .Select(Path.GetFileNameWithoutExtension)
        .OrderBy(name => name)
        .ToArray();

    public void Delete(string name) => File.Delete(PresetPath(name));

    internal Action ConfirmDeletion(string name)
    {
        string path = PresetPath(name);
        var modified = File.GetLastWriteTimeUtc(path);
        var original = File.ReadAllBytes(path);
        return () =>
        {
            if (File.GetLastWriteTimeUtc(path) != modified || !File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
                throw new IOException("파일이 변경되어 삭제 취소 / File changed, deletion cancelled");
            Delete(name);
        };
    }

    public string Export(string name, StartConfig config)
    {
        Catalog.Validate(config);
        Directory.CreateDirectory(ExportDirectory);
        string path = ExportPath(name);
        AtomicWrite(path, ConfigJson.Write(config));
        return path;
    }

    internal bool Exported(string name) => File.Exists(ExportPath(name));

    private string ExportPath(string name) => Path.Combine(ExportDirectory, Path.GetFileName(PresetPath(name)));

    private string PresetPath(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException(GameTerms.Text("프리셋 이름을 입력하세요.", "Enter a preset name."));
        if (name.Length > MaxNameLength ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name is "." or ".." || name.EndsWith('.') || name.EndsWith(' '))
            throw new InvalidDataException(GameTerms.Format(
                $"프리셋 이름을 확인하세요. {MaxNameLength}자를 넘거나, 마침표나 공백으로 끝나거나, 파일 이름에 쓸 수 없는 문자가 있으면 저장할 수 없습니다.",
                $"Check the preset name. It cannot exceed {MaxNameLength} characters, end with a period or space, or contain characters not allowed in file names."));
        return Path.Combine(PresetDirectory, name + ".json");
    }

    /// <summary>
    /// Stages the replacement beside the original so a failed write preserves the previous file.
    /// 쓰기 실패 시 기존 파일이 남도록 같은 디렉터리에 교체할 파일을 먼저 작성합니다.
    /// </summary>
    public static void AtomicWrite(string path, string text)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
