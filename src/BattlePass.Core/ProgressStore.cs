using System.Text.Json;

namespace BattlePass.Core;

/// <summary>Progresso local de um servidor. A identidade deve vir da conexão autenticada.</summary>
public sealed class PlayerProgress
{
    public string SteamId { get; set; } = "";
    public long Xp { get; set; }
    public HashSet<string> Claims { get; set; } = new();
}

public sealed class ProgressStore
{
    private readonly string directory;
    private readonly object gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public ProgressStore(string directory)
    {
        this.directory = directory;
        Directory.CreateDirectory(directory);
    }

    private string PlayerPath(string steamId)
    {
        if (steamId.Length != 17 || !ulong.TryParse(steamId, out _))
            throw new ArgumentException("SteamID64 inválido.", nameof(steamId));
        return Path.Combine(directory, steamId + ".json");
    }

    public PlayerProgress Read(string steamId)
    {
        lock (gate) return ReadUnlocked(steamId);
    }

    public PlayerProgress AddXp(string steamId, int amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        lock (gate)
        {
            var progress = ReadUnlocked(steamId);
            progress.Xp = checked(progress.Xp + amount);
            SaveUnlocked(progress);
            return progress;
        }
    }

    private PlayerProgress ReadUnlocked(string steamId)
    {
        var path = PlayerPath(steamId);
        if (!File.Exists(path)) return NewProgress(steamId);
        var progress = JsonSerializer.Deserialize<PlayerProgress>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Progresso vazio.");
        if (progress.SteamId != steamId || progress.Xp < 0 || progress.Claims == null)
            throw new InvalidDataException("Progresso inválido.");
        return progress;
    }

    private static PlayerProgress NewProgress(string steamId) =>
        new() { SteamId = steamId };

    private void SaveUnlocked(PlayerProgress progress)
    {
        var path = PlayerPath(progress.SteamId);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(progress, JsonOptions));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
