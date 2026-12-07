using System.Security.Cryptography;
using System.Text.Json;

namespace Manhwa.Core;

public sealed class AppUser
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..12];
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Most this person can spend on paid models in one day, in dollars. Null means no cap.</summary>
    public decimal? DailyCapUsd { get; set; }

    /// <summary>Ask before starting anything estimated above this many dollars. Null means never ask.</summary>
    public decimal? ConfirmAboveUsd { get; set; } = 1.00m;

    /// <summary>The guided tours this person has finished or skipped (e.g. "home", "project").</summary>
    public List<string> ToursSeen { get; set; } = [];
}

/// <summary>Accounts, saved to {dataDir}/users.json. Passwords are stored as salted PBKDF2-SHA256 hashes only.</summary>
public sealed class UserStore(string dataDir)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<AppUser>? _users;

    private string FilePath => Path.Combine(dataDir, "users.json");

    public IReadOnlyList<AppUser> All()
    {
        lock (this)
        {
            return [.. Loaded()];
        }
    }

    public bool Any() => All().Count > 0;

    public AppUser? Get(string? id) => id is null ? null : All().FirstOrDefault(u => u.Id == id);

    public AppUser? Verify(string username, string password)
    {
        var user = All().FirstOrDefault(u => u.Username.Equals(username.Trim(), StringComparison.OrdinalIgnoreCase));
        return user is not null && Check(password, user.PasswordHash) ? user : null;
    }

    public async Task<AppUser> CreateAsync(string username, string password, bool isAdmin, CancellationToken ct = default)
    {
        username = username.Trim();
        if (username.Length is < 2 or > 40 || !username.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'))
        {
            throw new ArgumentException("Usernames are 2 to 40 letters, numbers, dots, dashes or underscores.");
        }
        CheckPassword(password);
        AppUser? created = null;
        await UpdateAsync(list =>
        {
            if (list.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("That username is taken.");
            }
            created = new AppUser { Username = username, PasswordHash = Hash(password), IsAdmin = isAdmin };
            list.Add(created);
        }, ct);
        return created!;
    }

    public async Task<AppUser> ChangeAsync(string id, Action<AppUser> change, CancellationToken ct = default)
    {
        AppUser? user = null;
        await UpdateAsync(list =>
        {
            user = list.FirstOrDefault(u => u.Id == id) ?? throw new KeyNotFoundException("No such account.");
            change(user);
        }, ct);
        return user!;
    }

    public Task<AppUser> SetPasswordAsync(string id, string password, CancellationToken ct = default)
    {
        CheckPassword(password);
        return ChangeAsync(id, u => u.PasswordHash = Hash(password), ct);
    }

    public Task RemoveAsync(string id, CancellationToken ct = default) =>
        UpdateAsync(list =>
        {
            var user = list.FirstOrDefault(u => u.Id == id) ?? throw new KeyNotFoundException("No such account.");
            if (user.IsAdmin && list.Count(u => u.IsAdmin) == 1)
            {
                throw new InvalidOperationException("You can't remove the only admin.");
            }
            list.Remove(user);
        }, ct);

    private static void CheckPassword(string password)
    {
        if (password.Length < 8)
        {
            throw new ArgumentException("Passwords need at least 8 characters.");
        }
    }

    private async Task UpdateAsync(Action<List<AppUser>> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            List<AppUser> copy;
            lock (this)
            {
                copy = JsonSerializer.Deserialize<List<AppUser>>(JsonSerializer.Serialize(Loaded(), Options), Options)!;
            }
            change(copy);
            Directory.CreateDirectory(dataDir);
            var tmp = FilePath + ".tmp";
            await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(copy, Options), ct);
            File.Move(tmp, FilePath, overwrite: true);
            lock (this)
            {
                _users = copy;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private List<AppUser> Loaded()
    {
        if (_users is not null)
        {
            return _users;
        }
        _users = File.Exists(FilePath)
            ? JsonSerializer.Deserialize<List<AppUser>>(File.ReadAllText(FilePath), Options) ?? []
            : [];
        return _users;
    }

    private const int Iterations = 210_000;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Check(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out var iterations))
        {
            return false;
        }
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
