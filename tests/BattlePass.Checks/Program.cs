using BattlePass.Core;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("Falhou: " + name);
    Console.WriteLine("OK: " + name);
}

var pass = PassConfiguration.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "regras-core.exemplo.json"));
var defaultPass = PassConfiguration.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "passe.exemplo.json"));
Check(defaultPass.Levels.Count == 100, "passe padrao possui 100 niveis");
Check(defaultPass.Levels[9].RequiredXp == 4000 && defaultPass.Levels[99].RequiredXp == 94000, "progressao padrao ate o nivel 100");
Check(defaultPass.Levels.All(level => level.Free.Count > 0 && level.Vip.Count > 0), "ambas as trilhas possuem recompensas em todos os niveis");
var vip = VipList.Load(Path.Combine(Directory.GetCurrentDirectory(), "config", "vips.exemplo.txt"));
var claims = new HashSet<string>();
Check(PassRules.LevelForXp(pass, 99) == 0, "XP abaixo do primeiro nível");
Check(PassRules.LevelForXp(pass, 100) == 1, "primeiro nível desbloqueado");
Check(PassRules.LevelForXp(pass, 250) == 2, "segundo nível desbloqueado");
Check(!PassRules.CanClaim(pass, 100, 1, true, false, claims), "VIP exige autorização");
Check(PassRules.CanClaim(pass, 100, 1, true, true, claims), "VIP autorizado pode resgatar");
claims.Add(PassRules.ClaimKey(1, true));
Check(!PassRules.CanClaim(pass, 100, 1, true, true, claims), "resgate duplicado bloqueado");
Check(PassRules.CanClaim(pass, 100, 1, false, false, claims), "trilhas independentes");
Check(vip.Contains(76561198000000000UL) && !vip.Contains(76561198000000001UL), "lista VIP");
var tempPath = Path.Combine(Path.GetTempPath(), "dorn-pass-check-" + Guid.NewGuid().ToString("N"));
try
{
    var journal = new DornBattlePass.MailClaimJournal(Path.Combine(tempPath, "claims"));
    var journalId = "free:1:0";
    Check(journal.TryReserve("76561198000000000", journalId, "item"), "reservar entrega de correio");
    Check(!new DornBattlePass.MailClaimJournal(Path.Combine(tempPath, "claims")).TryReserve("76561198000000000", journalId, "item"), "impedir reserva duplicada apó reinício");
    Check(journal.TryReserve("76561198000000000", "free:1:1", "outro item"), "itens independentes na mesma recompensa");
    Check(journal.IsBlocked("76561198000000000", journalId) && !journal.IsCompleted("76561198000000000", journalId), "reserva pendente bloqueada");
    Check(journal.ReleasePending("76561198000000000", journalId), "administrador libera pendencia");
    Check(journal.TryReserve("76561198000000000", journalId, "novo envio"), "reserva pode ser refeita depois de liberar");
    journal.MarkCompleted("76561198000000000", journalId);
    Check(journal.IsCompleted("76561198000000000", journalId) && journal.IsBlocked("76561198000000000", journalId), "entrega concluida permanece bloqueada");
    Check(!journal.ReleasePending("76561198000000000", journalId), "nao liberar entrega concluida como pendencia");
    Check(journal.ArchiveForReset("76561198000000000", journalId), "reset arquiva registro concluido");
    Check(!journal.IsBlocked("76561198000000000", journalId), "reset permite novo resgate");
    Check(journal.IsBlocked("76561198000000000", "free:1:1"), "reset individual preserva outro item");
    var store = new ProgressStore(tempPath);
    var steamId = "76561198000000000";
    Check(store.AddXp(steamId, 100).Xp == 100, "salvar XP");
    Check(new ProgressStore(tempPath).Read(steamId).Xp == 100, "carregar XP após reinício");
    Check(store.AddXp(steamId, 50).Xp == 150, "acumular XP");
    try { store.AddXp(steamId, -1); throw new Exception("XP negativo aceito"); }
    catch (ArgumentOutOfRangeException) { Console.WriteLine("OK: rejeitar XP negativo"); }
    Check(store.Read("76561198000000001").Xp == 0, "progresso independente por jogador");
}
finally { if (Directory.Exists(tempPath)) Directory.Delete(tempPath, true); }
