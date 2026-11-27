using System.Text.Json;

namespace BattlePass.Core;

public sealed class PassConfiguration
{
    public string SeasonId { get; set; } = "";
    public string Name { get; set; } = "";
    public List<PassLevel> Levels { get; set; } = new();

    public static PassConfiguration Load(string path)
    {
        var configuration = JsonSerializer.Deserialize<PassConfiguration>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Configuração vazia.");
        configuration.Validate();
        return configuration;
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(SeasonId) || Levels.Count == 0)
            throw new InvalidDataException("Informe a temporada e ao menos um nível.");
        var previous = -1;
        for (var i = 0; i < Levels.Count; i++)
        {
            var level = Levels[i];
            if (level.Level != i + 1 || level.RequiredXp < 0 || level.RequiredXp <= previous)
                throw new InvalidDataException("Níveis devem ser sequenciais e XP total deve crescer.");
            foreach (var reward in level.Free.Concat(level.Vip))
                if (string.IsNullOrWhiteSpace(reward.Prefab) || reward.Amount <= 0 || reward.Quality < 1)
                    throw new InvalidDataException("Recompensa inválida: confira prefab, quantidade e qualidade.");
            previous = level.RequiredXp;
        }
    }
}

public sealed class PassLevel
{
    public int Level { get; set; }
    public int RequiredXp { get; set; }
    public List<ItemReward> Free { get; set; } = new();
    public List<ItemReward> Vip { get; set; } = new();
}

public sealed class ItemReward
{
    public string Prefab { get; set; } = "";
    public int Amount { get; set; }
    public int Quality { get; set; } = 1;
}

public static class PassRules
{
    public static int LevelForXp(PassConfiguration pass, long xp) =>
        pass.Levels.Where(level => xp >= level.RequiredXp).Select(level => level.Level).DefaultIfEmpty(0).Max();

    public static bool CanClaim(PassConfiguration pass, long xp, int level, bool vipTrack, bool hasVip, ISet<string> claimed)
    {
        var entry = pass.Levels.SingleOrDefault(item => item.Level == level);
        if (entry is null || xp < entry.RequiredXp || (vipTrack && !hasVip)) return false;
        if ((vipTrack ? entry.Vip : entry.Free).Count == 0) return false;
        return !claimed.Contains(ClaimKey(pass.SeasonId, level, vipTrack));
    }

    public static string ClaimKey(string seasonId, int level, bool vipTrack) =>
        $"{seasonId}:{level}:{(vipTrack ? "vip" : "free")}";
}
