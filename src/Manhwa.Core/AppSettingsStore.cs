using System.Text.Json;

namespace Manhwa.Core;

public sealed record AppSettings
{
    public string VoiceModel { get; init; } = "fish-audio/s3-pro:free";

    /// <summary>Chosen voice id; null means the model's default voice.</summary>
    public string? Voice { get; init; }

    /// <summary>Most to spend on paid models in one day, in dollars. Null means no cap.</summary>
    public decimal? DailyCapUsd { get; init; }

    /// <summary>Ask before starting anything estimated above this many dollars. Null means never ask.</summary>
    public decimal? ConfirmAboveUsd { get; init; } = 1.00m;
}

/// <summary>User choices saved to {dataDir}/settings.json, shared by the web app and the spike.</summary>
public sealed class AppSettingsStore(string dataDir)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string FilePath => Path.Combine(dataDir, "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new AppSettings();
        }
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var updated = change(Load());
            Directory.CreateDirectory(dataDir);
            await File.WriteAllTextAsync(FilePath, JsonSerializer.Serialize(updated, Options), ct);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }
}
