namespace BattlePass.Core;

/// <summary>Lista administrativa de SteamID64. A identidade deve ser obtida pelo servidor.</summary>
public sealed class VipList
{
    private readonly HashSet<ulong> _ids;

    private VipList(HashSet<ulong> ids) => _ids = ids;

    public static VipList Load(string path)
    {
        var ids = new HashSet<ulong>();
        var lineNumber = 0;
        foreach (var rawLine in File.ReadLines(path))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.Length != 17 || !ulong.TryParse(line, out var id) || id < 76561197960265728UL)
                throw new InvalidDataException($"SteamID64 inválido na linha {lineNumber}.");
            ids.Add(id);
        }
        return new VipList(ids);
    }

    public bool Contains(ulong steamId) => _ids.Contains(steamId);
}
