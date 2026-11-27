using BattlePass.Core;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("Falhou: " + name);
    Console.WriteLine("OK: " + name);
}

var pass = PassConfiguration.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "regras-core.exemplo.json"));
var vip = VipList.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "vips.exemplo.txt"));
var claims = new HashSet<string>();
Check(PassRules.LevelForXp(pass, 99) == 0, "XP abaixo do primeiro nível");
Check(PassRules.LevelForXp(pass, 100) == 1, "primeiro nível desbloqueado");
Check(PassRules.LevelForXp(pass, 250) == 2, "segundo nível desbloqueado");
Check(!PassRules.CanClaim(pass, 100, 1, true, false, claims), "VIP exige autorização");
Check(PassRules.CanClaim(pass, 100, 1, true, true, claims), "VIP autorizado pode resgatar");
claims.Add(PassRules.ClaimKey(pass.SeasonId, 1, true));
Check(!PassRules.CanClaim(pass, 100, 1, true, true, claims), "resgate duplicado bloqueado");
Check(PassRules.CanClaim(pass, 100, 1, false, false, claims), "trilhas independentes");
Check(vip.Contains(76561198000000000UL) && !vip.Contains(76561198000000001UL), "lista VIP");
var tempPath = Path.Combine(Path.GetTempPath(), "glitnir-pass-check-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProgressStore(tempPath);
    var steamId = "76561198000000000";
    Check(store.AddXp(steamId, pass.SeasonId, 100).Xp == 100, "salvar XP");
    Check(new ProgressStore(tempPath).Read(steamId, pass.SeasonId).Xp == 100, "carregar XP após reinício");
    Check(store.AddXp(steamId, pass.SeasonId, 50).Xp == 150, "acumular XP");
    try { store.AddXp(steamId, pass.SeasonId, -1); throw new Exception("XP negativo aceito"); }
    catch (ArgumentOutOfRangeException) { Console.WriteLine("OK: rejeitar XP negativo"); }
    try { store.Read(steamId, "outra-temporada"); throw new Exception("Temporada incorreta aceita"); }
    catch (InvalidOperationException) { Console.WriteLine("OK: impedir mistura de temporadas"); }
}
finally { if (Directory.Exists(tempPath)) Directory.Delete(tempPath, true); }
