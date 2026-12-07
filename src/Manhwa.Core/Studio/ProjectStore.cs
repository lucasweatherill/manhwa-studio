using System.Collections.Concurrent;
using System.Text.Json;

namespace Manhwa.Core.Studio;

/// <summary>Projects as JSON files: {dataDir}/projects/{id}/project.json, with generated files in the same folder.</summary>
public sealed class ProjectStore(string dataDir)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private readonly string _root = Path.Combine(dataDir, "projects");

    public string Folder(string id) => Path.Combine(_root, SafeId(id));

    public string FilePath(string id, string fileName)
    {
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains("..") || Path.IsPathRooted(fileName))
        {
            throw new ArgumentException("Invalid file name.");
        }
        return Path.Combine(Folder(id), fileName);
    }

    /// <summary>
    /// Deletes a story by moving its folder (settings, pictures, audio, videos) to {dataDir}/trash, so it can still be
    /// restored by moving the folder back into projects.
    /// </summary>
    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        var gate = _locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var folder = Folder(id);
            if (!Directory.Exists(folder))
            {
                throw new KeyNotFoundException($"Project {id} not found.");
            }
            var trash = Directory.CreateDirectory(Path.Combine(dataDir, "trash")).FullName;
            Directory.Move(folder, Path.Combine(trash, $"{SafeId(id)}-deleted-{DateTime.UtcNow:yyyyMMddHHmmss}"));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }
        var list = new List<Project>();
        foreach (var dir in Directory.EnumerateDirectories(_root))
        {
            if (await GetAsync(Path.GetFileName(dir), ct) is { } p)
            {
                list.Add(p);
            }
        }
        return list.OrderByDescending(p => p.UpdatedAt).ToList();
    }

    public async Task<Project?> GetAsync(string id, CancellationToken ct = default)
    {
        var file = Path.Combine(Folder(id), "project.json");
        if (!File.Exists(file))
        {
            return null;
        }
        await using var stream = File.OpenRead(file);
        return await JsonSerializer.DeserializeAsync<Project>(stream, Json, ct);
    }

    public async Task<Project> CreateAsync(string? title, CancellationToken ct = default)
    {
        var project = new Project
        {
            Id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("n")[..4],
            Title = string.IsNullOrWhiteSpace(title) ? "Untitled story" : title.Trim(),
        };
        Directory.CreateDirectory(Folder(project.Id));
        await SaveAsync(project, ct);
        return project;
    }

    /// <summary>
    /// Copies a story with its settings, styles, characters and their pictures, so it can be tested again
    /// without retyping. The episode is left out, and the copy's spend starts at zero.
    /// </summary>
    public async Task<Project> DuplicateAsync(string id, CancellationToken ct = default)
    {
        var source = await GetAsync(id, ct) ?? throw new KeyNotFoundException($"Project {id} not found.");
        var copy = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(source, Json), Json)!;
        copy.Id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("n")[..4];
        copy.Title = source.Title + " (copy)";
        copy.Episode = null;
        copy.SpentUsd = 0;
        copy.CreatedAt = copy.UpdatedAt = DateTimeOffset.UtcNow;
        Directory.CreateDirectory(Folder(copy.Id));
        var keep = source.Styles.Select(s => s.SampleFile)
            .Concat(source.Characters.Select(c => c.PortraitFile))
            .OfType<string>();
        foreach (var name in keep)
        {
            var from = FilePath(id, name);
            if (File.Exists(from))
            {
                File.Copy(from, FilePath(copy.Id, name), overwrite: true);
            }
        }
        await SaveAsync(copy, ct);
        return copy;
    }

    /// <summary>Loads, changes and saves a project under a per-project lock, so background jobs and edits don't clash.</summary>
    public async Task<Project> UpdateAsync(string id, Action<Project> change, CancellationToken ct = default)
    {
        var gate = _locks.GetOrAdd(SafeId(id), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var project = await GetAsync(id, ct) ?? throw new KeyNotFoundException($"Project {id} not found.");
            change(project);
            project.UpdatedAt = DateTimeOffset.UtcNow;
            await SaveAsync(project, ct);
            return project;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task SaveAsync(Project project, CancellationToken ct)
    {
        var file = Path.Combine(Folder(project.Id), "project.json");
        var temp = file + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(project, Json), ct);
        File.Move(temp, file, overwrite: true);
    }

    private static string SafeId(string id) =>
        string.Concat(id.Where(c => char.IsLetterOrDigit(c) || c == '-'));
}
