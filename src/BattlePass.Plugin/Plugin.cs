using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using Newtonsoft.Json;
using ServerSync;
using UnityEngine;

namespace DornBattlePass
{
    [BepInPlugin("Dorn.battlepass", "Dorn Battle Pass", "0.3.1")]
    [BepInDependency("MarketplaceAndServerNPCs", BepInDependency.DependencyFlags.HardDependency)]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        private const string DataKey = "dorn.battlepass.xp.v2";
        private const string ResetRequestRpc = "DornBattlePass_ResetRequest";
        private const string ResetApplyRpc = "DornBattlePass_ResetApply";
        private const string ResetStatusRpc = "DornBattlePass_ResetStatus";
        private static readonly ConfigSync Sync = new ConfigSync("Dorn.battlepass")
        { DisplayName = "Dorn Battle Pass", CurrentVersion = "0.3.1", MinimumRequiredVersion = "0.3.1", ModRequired = true };
        private static readonly CustomSyncedValue<string> ConfigData = new CustomSyncedValue<string>(Sync, "pass-config");
        private ConfigEntry<string> mailSender;
        private ConfigEntry<string> mailSubject;
        private ConfigEntry<int> mailExpiryMinutes;
        private PassConfig pass;
        private string configPath;
        private float nextReload;
        private string lastConfig;
        private bool showWindow;
        private ZRoutedRpc registeredRpc;

        private sealed class PassConfig
        {
            public string name { get; set; }
            public string subtitle { get; set; }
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
            new HarmonyLib.Harmony("dorn.battlepass.ui").PatchAll(typeof(Plugin).Assembly);
            configPath = Path.Combine(Paths.ConfigPath, "DornBattlePass", "passe.json");
            mailSender = Config.Bind("Correio", "Remetente", "Battle Pass", "Nome do remetente das recompensas.");
            mailSubject = Config.Bind("Correio", "Assunto", "Recompensa do passe", "Assunto do correio das recompensas.");
            mailExpiryMinutes = Config.Bind("Correio", "ExpiracaoMinutos", 43200, new ConfigDescription("Prazo de expiracao em minutos. Padrao: 43200 (30 dias).", new AcceptableValueRange<int>(1, 5256000)));
            auditWebhook = Config.Bind("Auditoria", "DiscordWebhook", "", "Webhook privado do Discord para auditoria; configuracao local do servidor.");
            var locked = Config.Bind("General", "Force server config", true,
                "Impede clientes de alterar as configura??es do servidor.");
            Sync.AddLockingConfigEntry(locked);
            ConfigData.ValueChanged += ApplyConfig;
            Sync.SourceOfTruthChanged += OnSourceOfTruthChanged;
            LoadServerConfig();
            new Terminal.ConsoleCommand("bpreset", "bpreset <nome do personagem> — redefine o passe de jogador conectado",
                (Terminal.ConsoleEvent)ResetCommand, false, false, false, false, false, false, null, false, false, true);
            new Terminal.ConsoleCommand("bpunlock", "bpunlock <nome ou SteamID64> <nivel> <free|vip> <numero do item>", (Terminal.ConsoleEvent)UnlockMailCommand, false, false, false, false, false, false, null, false, false, true);
            new Terminal.ConsoleCommand("bpaddxp", "bpaddxp <quantidade> <nome do personagem conectado>",
                (Terminal.ConsoleEvent)AddXpCommand, false, false, false, false, false, false, null, false, false, true);
            var marketplace = Type.GetType("Marketplace.OtherModsAPIs.ModAPI, kg.Marketplace");
            var register = marketplace == null ? null : marketplace.GetMethod("RegisterQuestReward");
            if (register == null) { Logger.LogError("API de recompensas do Marketplace não encontrada."); return; }
            register.Invoke(null, new object[] { "BattlePass_XP", "XP do passe", (Action<string[]>)AddMarketplaceXp, null,
                (Func<string[], string>)(args => args.Length > 0 ? "+" + args[0] + " XP do passe" : "XP do passe") });
            var registerDialogue = marketplace.GetMethod("RegisterDialogueCommand", new[] { typeof(string), typeof(Action<string[]>) });
            if (registerDialogue == null) Logger.LogWarning("API de comandos de dialogo do Marketplace nao encontrada.");
            else { registerDialogue.Invoke(null, new object[] { "BattlePass_XP", (Action<string[]>)AddMarketplaceXp }); Logger.LogInfo("Comando de dialogo BattlePass_XP registrado."); }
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
            DestroyPassUi();
            new HarmonyLib.Harmony("dorn.battlepass.ui").UnpatchSelf();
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
                    using (var resource = typeof(Plugin).Assembly.GetManifestResourceStream("DornBattlePass.DefaultPass.json"))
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
            EnsureServerVipFile();
            UpdateVipStatus();
            UpdateMailState();
            if (Time.unscaledTime >= nextReload) { nextReload = Time.unscaledTime + 5f; LoadServerConfig(); }
            if (showWindow && Input.GetKeyDown(KeyCode.Escape)) SetPassVisible(false);
            UpdateFloatingButton();
            UpdatePassUi();
        }

        private void RegisterRpcs()
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == registeredRpc) return;
            rpc.Register<int, bool, long>("DornBP_MailClaim", OnMailClaim);
            rpc.Register<long>("DornBP_MailClaimAll", OnMailClaimAll);
            rpc.Register("DornBP_MailStateRequest", OnMailStateRequest);
            rpc.Register<string>("DornBP_MailState", OnMailState);
            rpc.Register<string>("DornBP_MailResult", OnMailResult);
            rpc.Register<string>("DornBP_Unlock", OnUnlockRequest);
            rpc.Register("DornBP_VipStatusRequest", OnVipStatusRequest);
            rpc.Register<bool>("DornBP_VipStatusResult", OnVipStatusResult);
            rpc.Register<string, int>(AddXpRequestRpc, OnAddXpRequest);
            rpc.Register<int>(AddXpApplyRpc, OnAddXpApply);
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
            RegisterRpcs();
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
            var local = Player.m_localPlayer;
            var matchesLocal = local != null && string.Equals(local.GetPlayerName(), name, StringComparison.OrdinalIgnoreCase);
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null || matchesLocal) return "Passe: há mais de um personagem conectado com esse nome; reset cancelado.";
                match = peer;
            }
            if (matchesLocal)
            {
                try { ResetLocalProgress(); return "Passe: progresso de " + name + " redefinido neste mundo."; }
                catch (Exception e) { Logger.LogError("Falha ao redefinir passe: " + e); return "Passe: não foi possível redefinir o progresso: " + e.Message; }
            }
            if (match == null) return "Passe: personagem nao encontrado entre os jogadores conectados.";
            if (pass == null) return "Passe: configuracao indisponivel; reset cancelado.";
            string steamId;
            if (!SteamIdFor(match, out steamId)) return "Passe: SteamID indisponivel; reset cancelado.";
            try
            {
                var journal = MailJournal;
                foreach (var level in pass.levels)
                    foreach (var vip in new[] { false, true })
                    {
                        var rewards = vip ? level.vip : level.free;
                        if (rewards == null) continue;
                        for (var i = 0; i < rewards.Count; i++) journal.ArchiveForReset(steamId, MailIdentity(vip, level.level, i));
                    }
                ZRoutedRpc.instance.InvokeRoutedRPC(match.m_uid, ResetApplyRpc);
                OnMailStateRequest(match.m_uid);
                Logger.LogInfo("Reset do passe solicitado para " + name);
                return "Passe: registros redefinidos; reset de XP enviado a " + name + ". Aplicacao no personagem ainda nao confirmada.";
            }
            catch (Exception e) { Logger.LogError("Falha ao redefinir registros: " + e); return "Passe: falha no reset; alguns registros podem ter sido alterados. Confira o log do servidor."; }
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
                ResetLocalProgress();
                Logger.LogInfo("O servidor redefiniu o progresso do passe neste mundo.");
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "Progresso do passe redefinido.");
            }
            catch (Exception e) { Logger.LogError("Não foi possível redefinir o passe: " + e); }
        }

        private void ResetLocalProgress()
        {
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null) throw new InvalidOperationException("Jogador ou mundo indisponível.");
            player.m_customData.Remove(DataKey);
            renderedState = null;
            nextBadgeUpdate = 0;
        }

        private long CurrentXp(Player player)
        {
            if (ZNet.instance == null || pass == null) return 0;
            string raw;
            if (!player.m_customData.TryGetValue(DataKey, out raw)) return 0;
            long xp;
            if (!long.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out xp) || xp < 0)
                throw new InvalidDataException("XP do passe inválido.");
            return xp;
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
                var total = AddCharacterXp(amount);
                Logger.LogInfo("XP do passe atualizado: " + total);
            }
            catch (Exception e) { Logger.LogError("Falha ao registrar XP do passe: " + e); }
        }
    }
}
