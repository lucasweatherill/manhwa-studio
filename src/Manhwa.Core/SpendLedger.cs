using System.Text.Json;

namespace Manhwa.Core;

/// <summary>Thrown before a paid call when the daily cap or a story's budget is used up.</summary>
public sealed class BudgetException(string message) : InvalidOperationException(message);

public sealed record SpendEntry(DateTimeOffset At, string Day, string? ProjectId, string Kind, string Model, decimal Cost);

/// <summary>
/// Every paid model call, by story, kind and model, saved to {dataDir}/spend.json (last 90 days). Also the guard that
/// stops paid calls once today's spend reaches the daily cap, or a story's spend reaches its budget. Free models
/// (ids ending in ":free") always go through.
/// </summary>
public sealed class SpendLedger(string dataDir)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };
    private static readonly AsyncLocal<string?> Current = new();
    private readonly object _gate = new();
    private List<SpendEntry>? _entries;

    /// <summary>The story the current request or background job is working on, for the record and its budget.</summary>
    public static string? CurrentProject
    {
        get => Current.Value;
        set => Current.Value = value;
    }

    /// <summary>The account that owns a story (null for none), so caps and totals are per person.</summary>
    public Func<string?, string?> OwnerOf { get; set; } = _ => null;

    /// <summary>An account's daily cap in dollars, or null for no cap.</summary>
    public Func<string?, decimal?> DailyCap { get; set; } = _ => null;

    /// <summary>A story's budget in dollars (null for no budget) and what it has spent so far.</summary>
    public Func<string, (decimal? Budget, decimal Spent)> ProjectBudget { get; set; } = _ => (null, 0);

    private string FilePath => Path.Combine(dataDir, "spend.json");

    public static string Today => DateTime.Now.ToString("yyyy-MM-dd");

    public static bool IsFree(string model) => model.EndsWith(":free", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<SpendEntry> Entries()
    {
        lock (_gate)
        {
            return [.. Loaded()];
        }
    }

    /// <summary>Today's spend by one account (all of its stories).</summary>
    public decimal SpentToday(string? owner) =>
        Entries().Where(e => e.Day == Today && e.ProjectId is not null && OwnerOf(e.ProjectId) == owner).Sum(e => e.Cost);

    public decimal SpentOn(string projectId) => Entries().Where(e => e.ProjectId == projectId).Sum(e => e.Cost);

    /// <summary>Throws <see cref="BudgetException"/> if a paid call to this model should not be made now.</summary>
    public void Check(string model)
    {
        if (IsFree(model))
        {
            return;
        }
        var owner = CurrentProject is { } pid ? OwnerOf(pid) : null;
        if (CurrentProject is not null && DailyCap(owner) is { } cap)
        {
            var today = SpentToday(owner);
            if (today >= cap)
            {
                throw new BudgetException(
                    $"Today's spending cap of ${cap:0.00} is reached (${today:0.00} spent). Raise it on the Spending page, or carry on tomorrow.");
            }
        }
        if (CurrentProject is { } id && ProjectBudget(id) is ({ } budget, var spent))
        {
            if (spent >= budget)
            {
                throw new BudgetException(
                    $"This story's budget of ${budget:0.00} is used up (${spent:0.00} spent). Raise it on the Spending page to carry on.");
            }
        }
    }

    public void Record(string kind, string model, decimal cost)
    {
        if (cost <= 0 && IsFree(model))
        {
            return;
        }
        lock (_gate)
        {
            var entries = Loaded();
            entries.Add(new SpendEntry(DateTimeOffset.UtcNow, Today, CurrentProject, kind, model, cost));
            var cutoff = DateTimeOffset.UtcNow.AddDays(-90);
            entries.RemoveAll(e => e.At < cutoff);
            try
            {
                Directory.CreateDirectory(dataDir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(entries, Options));
                File.Move(tmp, FilePath, overwrite: true);
            }
            catch (IOException)
            {
                // The record is a convenience; never fail a paid call because it could not be saved.
            }
        }
    }

    private List<SpendEntry> Loaded()
    {
        if (_entries is not null)
        {
            return _entries;
        }
        try
        {
            _entries = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<List<SpendEntry>>(File.ReadAllText(FilePath), Options) ?? []
                : [];
        }
        catch (JsonException)
        {
            _entries = [];
        }
        return _entries;
    }
}
