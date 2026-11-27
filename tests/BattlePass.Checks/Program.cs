using BattlePass.Core;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("Falhou: " + name);
    Console.WriteLine("OK: " + name);
}

var pass = PassConfiguration.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "passe.exemplo.json"));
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
