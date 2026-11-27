using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using Newtonsoft.Json;
using ServerSync;
using UnityEngine;

namespace GlitnirBattlePass
{
    [BepInPlugin("dorn.glitnir.battlepass", "Glitnir Battle Pass", "0.0.1")]
    [BepInDependency("MarketplaceAndServerNPCs", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string DataKey = "dorn.glitnir.battlepass.progress.v1";
        private const string ClaimsKey = "dorn.glitnir.battlepass.claims.v1";
        private const string ResetRequestRpc = "GlitnirPass_ResetRequest";
        private const string ResetApplyRpc = "GlitnirPass_ResetApply";
        private const string ResetStatusRpc = "GlitnirPass_ResetStatus";
        private static readonly ConfigSync Sync = new ConfigSync("dorn.glitnir.battlepass")
        { DisplayName = "Glitnir Battle Pass", CurrentVersion = "0.0.1", MinimumRequiredVersion = "0.0.1", ModRequired = true };
        private static readonly CustomSyncedValue<string> ConfigData = new CustomSyncedValue<string>(Sync, "pass-config");
        private PassConfig pass;
        private string configPath;
        private float nextReload;
        private string lastConfig;
        private bool showWindow;
        private Vector2 scroll;
        private ZRoutedRpc registeredRpc;

        private sealed class PassConfig
        {
            public string name { get; set; }
            public List<Level> levels { get; set; }
        }
        private sealed class Level
        {
            public int level { get; set; }
            public long requiredXp { get; set; }
            public List<Reward> free { get; set; }
            public List<Reward> vip { get; set; }
        }
        private sealed class Reward { public string prefab { get; set; } public int amount { get; set; } public int quality { get; set; } = 1; }

        private void Awake()
        {
            configPath = Path.Combine(Paths.ConfigPath, "GlitnirBattlePass", "passe.json");
            var locked = Config.Bind("General", "Force server config", true,
                "Impede clientes de alterar as configura??es do servidor.");
            Sync.AddLockingConfigEntry(locked);
            ConfigData.ValueChanged += ApplyConfig;
            Sync.SourceOfTruthChanged += OnSourceOfTruthChanged;
            LoadServerConfig();
            new Terminal.ConsoleCommand("bpreset", "bpreset <nome do personagem> — redefine o passe de jogador conectado",
                (Terminal.ConsoleEvent)ResetCommand, false, false, false, false, false, false, null, false, false, true);
            var marketplace = Type.GetType("Marketplace.OtherModsAPIs.ModAPI, kg.Marketplace");
            var register = marketplace == null ? null : marketplace.GetMethod("RegisterQuestReward");
            if (register == null) { Logger.LogError("API de recompensas do Marketplace não encontrada."); return; }
            register.Invoke(null, new object[] { "BattlePass_XP", "XP do passe", (Action<string[]>)AddMarketplaceXp, null,
                (Func<string[], string>)(args => args.Length > 0 ? "+" + args[0] + " XP do passe" : "XP do passe") });
            Logger.LogWarning("Battle Pass experimental: resgate e VIP ainda não estão implementados.");
        }

        private void OnSourceOfTruthChanged(bool isSourceOfTruth)
        {
            // Releia mesmo que o arquivo n?o tenha mudado desde a ?ltima sess?o.
            lastConfig = null;
            nextReload = 0;
            if (isSourceOfTruth) LoadServerConfig();
        }

        private void OnDestroy()
        {
            ConfigData.ValueChanged -= ApplyConfig;
            Sync.SourceOfTruthChanged -= OnSourceOfTruthChanged;
        }

        private void LoadServerConfig()
        {
            if (!Sync.IsSourceOfTruth) return;
            // Um cliente conectado usa exclusivamente o JSON recebido do servidor.
            if (ZNet.instance != null && !ZNet.instance.IsServer()) return;
            try
            {
                if (!File.Exists(configPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(configPath));
                    using (var resource = typeof(Plugin).Assembly.GetManifestResourceStream("GlitnirBattlePass.DefaultPass.json"))
                    {
                        if (resource == null) throw new InvalidOperationException("Configura??o padr?o n?o encontrada.");
                        using (var output = File.Create(configPath)) resource.CopyTo(output);
                    }
                    Logger.LogInfo("Configura??o inicial criada em " + configPath);
                }
                var raw = File.ReadAllText(configPath);
                if (raw == lastConfig) return;
                ValidateConfig(raw);
                ConfigData.Value = raw;
                lastConfig = raw;
                Logger.LogInfo("Configura??o do passe carregada e publicada via ServerSync.");
            }
            catch (Exception e) { Logger.LogError("Configuração do passe inválida: " + e.Message); }
        }

        private static PassConfig ValidateConfig(string raw)
        {
            var value = JsonConvert.DeserializeObject<PassConfig>(raw);
            if (value == null || string.IsNullOrWhiteSpace(value.name) || value.levels == null || value.levels.Count == 0)
                throw new InvalidDataException("Informe o nome do passe e os níveis.");
            long last = -1;
            for (var i = 0; i < value.levels.Count; i++)
            {
                var level = value.levels[i];
                if (level == null || level.level != i + 1 || level.requiredXp < 0 || level.requiredXp <= last)
                    throw new InvalidDataException("Níveis devem ser sequenciais e o XP crescente.");
                foreach (var list in new[] { level.free, level.vip })
                    if (list != null) foreach (var reward in list)
                        if (reward == null || string.IsNullOrWhiteSpace(reward.prefab) || reward.amount <= 0 || reward.quality < 1)
                            throw new InvalidDataException("Recompensa inválida.");
                last = level.requiredXp;
            }
            return value;
        }

        private void ApplyConfig()
        {
            try { pass = ValidateConfig(ConfigData.Value); }
            catch (Exception e) { pass = null; Logger.LogWarning("Passe indisponível: " + e.Message); }
        }

        private void Update()
        {
            RegisterRpcs();
            if (Time.unscaledTime >= nextReload) { nextReload = Time.unscaledTime + 5f; LoadServerConfig(); }
            if (Input.GetKeyDown(KeyCode.F7) && Player.m_localPlayer != null) showWindow = !showWindow;
        }

        private void RegisterRpcs()
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == registeredRpc) return;
            rpc.Register<string>(ResetRequestRpc, OnResetRequest);
            rpc.Register(ResetApplyRpc, OnResetApply);
            rpc.Register<string>(ResetStatusRpc, OnResetStatus);
            registeredRpc = rpc;
        }

        private void ResetCommand(Terminal.ConsoleEventArgs args)
        {
            if (args.Args.Length < 2)
            { args.Context.AddString("Uso: bpreset <nome do personagem conectado>"); return; }
            var name = string.Join(" ", args.Args, 1, args.Args.Length - 1).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            { args.Context.AddString("Passe: nome de personagem inválido."); return; }
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            { args.Context.AddString("Passe: conecte-se ao servidor antes de usar o comando."); return; }
            if (ZNet.instance.IsServer()) { args.Context.AddString(ResetOnServer(name)); return; }
            if (!Sync.InitialSyncDone || Sync.IsSourceOfTruth || !Sync.IsAdmin)
            { args.Context.AddString("Passe: comando restrito a administradores validados pelo servidor."); return; }
            var server = ZNet.instance.GetServerPeer();
            if (server == null) { args.Context.AddString("Passe: conexão com o servidor indisponível."); return; }
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, ResetRequestRpc, name);
            args.Context.AddString("Passe: solicitação de reset enviada ao servidor.");
        }

        private void OnResetRequest(long sender, string name)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
            var admin = ZNet.instance.GetPeer(sender);
            if (admin == null || admin.m_socket == null || !ZNet.instance.IsAdmin(admin.m_socket.GetHostName()))
            { Logger.LogWarning("Solicitação de reset recusada: remetente não é administrador."); return; }
            var status = ResetOnServer(name);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResetStatusRpc, status);
        }

        private string ResetOnServer(string name)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null ||
                string.IsNullOrWhiteSpace(name) || name.Length > 128) return "Passe: nome de personagem inválido.";
            ZNetPeer match = null;
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) return "Passe: há mais de um personagem conectado com esse nome; reset cancelado.";
                match = peer;
            }
            if (match == null) return "Passe: personagem não encontrado entre os jogadores conectados.";
            ZRoutedRpc.instance.InvokeRoutedRPC(match.m_uid, ResetApplyRpc);
            Logger.LogInfo("Reset do passe solicitado para o personagem " + name);
            return "Passe: solicitação enviada a " + name + ". A aplicação no personagem ainda não foi confirmada.";
        }

        private void OnResetStatus(long sender, string message)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null ||
                sender != ZNet.instance.GetServerPeer().m_uid) return;
            Logger.LogInfo(message);
            if (Console.instance != null) Console.instance.AddString(message);
        }

        private void OnResetApply(long sender)
        {
            if (ZRoutedRpc.instance == null || ZNet.instance == null || ZNet.instance.GetServerPeer() == null ||
                sender != ZNet.instance.GetServerPeer().m_uid || Player.m_localPlayer == null) return;
            try
            {
                var player = Player.m_localPlayer;
                var world = ZNet.instance.GetWorldUID().ToString();
                string raw;
                if (player.m_customData.TryGetValue(DataKey, out raw))
                {
                    var progress = JsonConvert.DeserializeObject<Dictionary<string, long>>(raw);
                    if (progress == null) throw new InvalidDataException("Progresso inválido.");
                    progress.Remove(world);
                    player.m_customData[DataKey] = JsonConvert.SerializeObject(progress);
                }
                if (player.m_customData.TryGetValue(ClaimsKey, out raw))
                {
                    var claims = JsonConvert.DeserializeObject<HashSet<string>>(raw);
                    if (claims == null) throw new InvalidDataException("Resgates inválidos.");
                    claims.RemoveWhere(key => key.StartsWith(world + ":", StringComparison.Ordinal));
                    player.m_customData[ClaimsKey] = JsonConvert.SerializeObject(claims);
                }
                Logger.LogInfo("O servidor redefiniu o progresso do passe neste mundo.");
            }
            catch (Exception e) { Logger.LogError("Não foi possível redefinir o passe: " + e); }
        }

        private void OnGUI()
        {
            if (!showWindow || Player.m_localPlayer == null) return;
            GUILayout.BeginArea(new Rect(30, 30, 600, Mathf.Min(Screen.height - 60, 700)), GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label(pass == null ? "Passe indisponível" : pass.name);
            if (GUILayout.Button("Fechar", GUILayout.Width(80))) showWindow = false;
            GUILayout.EndHorizontal();
            if (pass != null)
            {
                long xp;
                try { xp = CurrentXp(Player.m_localPlayer); }
                catch (Exception e) { GUILayout.Label("Erro no progresso: " + e.Message); GUILayout.EndArea(); return; }
                GUILayout.Label("XP: " + xp);
                scroll = GUILayout.BeginScrollView(scroll);
                foreach (var level in pass.levels)
                {
                    GUILayout.Label("Nível " + level.level + " | " + level.requiredXp + " XP " + (xp >= level.requiredXp ? "(desbloqueado)" : "(bloqueado)"));
                    GUILayout.Label("Grátis: " + FormatRewards(level.free));
                    if (xp >= level.requiredXp && level.free != null && level.free.Count > 0 && GUILayout.Button("Resgatar grátis — nível " + level.level))
                        ClaimFree(level);
                    GUILayout.Label("VIP: " + FormatRewards(level.vip));
                }
                GUILayout.EndScrollView();
                GUILayout.Label("Resgate VIP em desenvolvimento.");
            }
            GUILayout.EndArea();
        }

        private static string FormatRewards(List<Reward> rewards)
        {
            if (rewards == null || rewards.Count == 0) return "—";
            return string.Join(", ", rewards.ConvertAll(r => r.amount + "x " + r.prefab).ToArray());
        }

        private void ClaimFree(Level level)
        {
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || ZNetScene.instance == null || pass == null || CurrentXp(player) < level.requiredXp) return;
            try
            {
                string raw;
                var claims = player.m_customData.TryGetValue(ClaimsKey, out raw)
                    ? JsonConvert.DeserializeObject<HashSet<string>>(raw) : new HashSet<string>();
                if (claims == null) throw new InvalidDataException("Registro de resgates inválido.");
                var inventory = player.GetInventory();
                for (var i = 0; i < level.free.Count; i++)
                {
                    var reward = level.free[i];
                    var key = ZNet.instance.GetWorldUID() + ":free:" + level.level + ":" + i;
                    if (claims.Contains(key)) continue;
                    var prefab = ZNetScene.instance.GetPrefab(reward.prefab);
                    if (prefab == null || !inventory.CanAddItem(prefab, reward.amount))
                    {
                        Logger.LogWarning("Resgate interrompido: item inexistente ou inventário sem espaço: " + reward.prefab);
                        return;
                    }
                    var item = inventory.AddItem(reward.prefab, reward.amount, reward.quality, 0, 0L, "", true, true);
                    if (item == null) { Logger.LogWarning("Não foi possível entregar " + reward.prefab); return; }
                    claims.Add(key);
                    player.m_customData[ClaimsKey] = JsonConvert.SerializeObject(claims);
                }
            }
            catch (Exception e) { Logger.LogError("Falha ao resgatar recompensas: " + e); }
        }

        private long CurrentXp(Player player)
        {
            if (ZNet.instance == null || pass == null) return 0;
            string raw;
            if (!player.m_customData.TryGetValue(DataKey, out raw)) return 0;
            var data = JsonConvert.DeserializeObject<Dictionary<string, long>>(raw);
            if (data == null) throw new InvalidDataException("Dados de progresso vazios.");
            long xp;
            return data.TryGetValue(ZNet.instance.GetWorldUID().ToString(), out xp) ? xp : 0;
        }

        private void AddMarketplaceXp(string[] args)
        {
            int amount;
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || pass == null || args == null || args.Length != 1 ||
                !int.TryParse(args[0], out amount) || amount <= 0)
            {
                Logger.LogWarning("Não foi possível registrar XP do passe: jogador, mundo ou quantidade inválida.");
                return;
            }
            try
            {
                string raw;
                Dictionary<string, long> progress;
                if (!player.m_customData.TryGetValue(DataKey, out raw)) progress = new Dictionary<string, long>();
                else progress = JsonConvert.DeserializeObject<Dictionary<string, long>>(raw)
                    ?? throw new InvalidOperationException("Dados de progresso vazios.");
                var key = ZNet.instance.GetWorldUID().ToString();
                long current;
                progress.TryGetValue(key, out current);
                progress[key] = checked(current + amount);
                player.m_customData[DataKey] = JsonConvert.SerializeObject(progress);
                Logger.LogInfo("XP do passe atualizado: " + progress[key]);
            }
            catch (Exception e) { Logger.LogError("Falha ao registrar XP do passe: " + e); }
        }
    }
}
