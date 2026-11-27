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
    [BepInPlugin("Dorn.battlepass", "Dorn Battle Pass", "0.4.1")]
    [BepInDependency("MarketplaceAndServerNPCs", BepInDependency.DependencyFlags.HardDependency)]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        private const string DataKey = "dorn.battlepass.xp.v2";
        private const string ResetRequestRpc = "DornBattlePass_ResetRequest";
        private const string ResetApplyRpc = "DornBattlePass_ResetApply";
        private const string ResetStatusRpc = "DornBattlePass_ResetStatus";
        private static readonly ConfigSync Sync = new ConfigSync("Dorn.battlepass")
        { DisplayName = "Dorn Battle Pass", CurrentVersion = "0.4.1", MinimumRequiredVersion = "0.4.1", ModRequired = true };
        private static readonly CustomSyncedValue<string> ConfigData = new CustomSyncedValue<string>(Sync, "pass-config");
        private ConfigEntry<string> mailSender;
        private ConfigEntry<string> mailSubject;
        private ConfigEntry<string> mailMessage;
        private ConfigEntry<int> mailExpiryMinutes;
        private ConfigFile legacyConfig;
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
            language = Config.Bind("General", "Language", "English", new ConfigDescription("Language for dedicated server messages. Clients use the language selected in Valheim.", new AcceptableValueList<string>("English", "Portuguese")));
            var legacy = new ConfigFile(Config.ConfigFilePath, false) { SaveOnConfigSet = false };
            legacyConfig = legacy;
            var previousSender = legacy.Bind("Correio", "Remetente", "Battle Pass", "").Value;
            var previousSubject = legacy.Bind("Correio", "Assunto", "Recompensa do passe", "").Value;
            var previousExpiry = legacy.Bind("Correio", "ExpiracaoMinutos", 43200, "").Value;
            var previousWebhook = legacy.Bind("Auditoria", "DiscordWebhook", "", "").Value;
            mailSender = Config.Bind("Mail", "Sender", previousSender, "Sender shown on reward mail.");
            mailSubject = Config.Bind("Mail", "Subject", previousSubject == "Recompensa do passe" ? "Battle Pass reward" : previousSubject, "Subject shown on reward mail.");
            mailMessage = Config.Bind("Mail", "Message", MailTemplate.DefaultEnglish, "Reward mail text. Use {level} for the level and {track} for the free or VIP track.");
            mailExpiryMinutes = Config.Bind("Mail", "ExpiryMinutes", previousExpiry, new ConfigDescription("Mail expiration in minutes. Default: 43200 (30 days).", new AcceptableValueRange<int>(1, 5256000)));
            auditWebhook = Config.Bind("Audit", "DiscordWebhook", previousWebhook, "Private Discord audit webhook; configure on the server only. Leave blank to disable.");
            var locked = Config.Bind("General", "Force server config", true,
                "Prevent clients from changing server settings.");
            Sync.AddLockingConfigEntry(locked);
            ConfigData.ValueChanged += ApplyConfig;
            Sync.SourceOfTruthChanged += OnSourceOfTruthChanged;
            LoadServerConfig();
            new Terminal.ConsoleCommand("bpreset", Tr("bpreset <online character> - resets the player's pass", "bpreset <personagem conectado> - redefine o passe"),
                (Terminal.ConsoleEvent)ResetCommand, false, false, false, false, false, false, null, false, false, true);
            new Terminal.ConsoleCommand("bpunlock", Tr("bpunlock <name or SteamID64> <level> <free|vip> <item number>", "bpunlock <nome ou SteamID64> <nivel> <free|vip> <numero do item>"), (Terminal.ConsoleEvent)UnlockMailCommand, false, false, false, false, false, false, null, false, false, true);
            new Terminal.ConsoleCommand("bpaddxp", Tr("bpaddxp <amount> <online character>", "bpaddxp <quantidade> <personagem conectado>"),
                (Terminal.ConsoleEvent)AddXpCommand, false, false, false, false, false, false, null, false, false, true);
            var marketplace = Type.GetType("Marketplace.OtherModsAPIs.ModAPI, kg.Marketplace");
            var register = marketplace == null ? null : marketplace.GetMethod("RegisterQuestReward");
            if (register == null) { Logger.LogError(Tr("Marketplace quest reward API not found.", "API de recompensas do Marketplace n\u00e3o encontrada.")); return; }
            register.Invoke(null, new object[] { "BattlePass_XP", Tr("Battle Pass XP", "XP do passe"), (Action<string[]>)AddMarketplaceXp, null,
                (Func<string[], string>)(args => args.Length > 0 ? "+" + args[0] + Tr(" Battle Pass XP", " XP do passe") : Tr("Battle Pass XP", "XP do passe")) });
            var registerDialogue = marketplace.GetMethod("RegisterDialogueCommand", new[] { typeof(string), typeof(Action<string[]>) });
            if (registerDialogue == null) Logger.LogWarning(Tr("Marketplace dialogue command API not found.", "API de comandos de dialogo do Marketplace nao encontrada."));
            else { registerDialogue.Invoke(null, new object[] { "BattlePass_XP", (Action<string[]>)AddMarketplaceXp }); Logger.LogInfo(Tr("BattlePass_XP dialogue command registered.", "Comando de dialogo BattlePass_XP registrado.")); }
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
                        if (resource == null) throw new InvalidOperationException(Tr("Default configuration not found.", "Configuração padrão não encontrada."));
                        using (var output = File.Create(configPath)) resource.CopyTo(output);
                    }
                    Logger.LogInfo(Tr("Default configuration created at ", "Configuração inicial criada em ") + configPath);
                }
                var raw = File.ReadAllText(configPath);
                if (raw == lastConfig) return;
                ValidateConfig(raw);
                ConfigData.Value = raw;
                lastConfig = raw;
                Logger.LogInfo(Tr("Battle Pass configuration loaded and published through ServerSync.", "Configuração do passe carregada e publicada via ServerSync."));
            }
            catch (Exception e) { Logger.LogError(Tr("Invalid Battle Pass configuration: ", "Configura\u00e7\u00e3o do passe inv\u00e1lida: ") + e.Message); }
        }

        private static PassConfig ValidateConfig(string raw)
        {
            var value = JsonConvert.DeserializeObject<PassConfig>(raw);
            if (value == null || string.IsNullOrWhiteSpace(value.name) || value.levels == null || value.levels.Count == 0)
                throw new InvalidDataException(Tr("Provide the pass name and levels.", "Informe o nome do passe e os n\u00edveis."));
            long last = -1;
            for (var i = 0; i < value.levels.Count; i++)
            {
                var level = value.levels[i];
                if (level == null || level.level != i + 1 || level.requiredXp < 0 || level.requiredXp <= last)
                    throw new InvalidDataException(Tr("Levels must be sequential and XP requirements must increase.", "N\u00edveis devem ser sequenciais e o XP crescente."));
                foreach (var list in new[] { level.free, level.vip })
                    if (list != null) foreach (var reward in list)
                        if (reward == null || string.IsNullOrWhiteSpace(reward.prefab) || reward.amount <= 0 || reward.quality < 1)
                            throw new InvalidDataException(Tr("Invalid reward.", "Recompensa inv\u00e1lida."));
                last = level.requiredXp;
            }
            return value;
        }

        private void ApplyConfig()
        {
            try { pass = ValidateConfig(ConfigData.Value); }
            catch (Exception e) { pass = null; Logger.LogWarning(Tr("Battle Pass unavailable: ", "Passe indispon\u00edvel: ") + e.Message); }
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
            { args.Context.AddString(Tr("Usage: bpreset <online character name>", "Uso: bpreset <nome do personagem conectado>")); return; }
            var name = string.Join(" ", args.Args, 1, args.Args.Length - 1).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            { args.Context.AddString(Tr("Battle Pass: invalid character name.", "Passe: nome de personagem inv\u00e1lido.")); return; }
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            { args.Context.AddString(Tr("Battle Pass: connect to the server before using this command.", "Passe: conecte-se ao servidor antes de usar o comando.")); return; }
            RegisterRpcs();
            if (ZNet.instance.IsServer()) { args.Context.AddString(ResetOnServer(name)); return; }
            if (!Sync.InitialSyncDone || Sync.IsSourceOfTruth || !Sync.IsAdmin)
            { args.Context.AddString(Tr("Battle Pass: command restricted to server-validated administrators.", "Passe: comando restrito a administradores validados pelo servidor.")); return; }
            var server = ZNet.instance.GetServerPeer();
            if (server == null) { args.Context.AddString(Tr("Battle Pass: server connection unavailable.", "Passe: conex\u00e3o com o servidor indispon\u00edvel.")); return; }
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, ResetRequestRpc, name);
            args.Context.AddString(Tr("Battle Pass: reset request sent to server.", "Passe: solicita\u00e7\u00e3o de reset enviada ao servidor."));
        }

        private void OnResetRequest(long sender, string name)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
            var admin = ZNet.instance.GetPeer(sender);
            if (admin == null || admin.m_socket == null || !ZNet.instance.IsAdmin(admin.m_socket.GetHostName()))
            { Logger.LogWarning(Tr("Reset request rejected: sender is not an administrator.", "Solicita\u00e7\u00e3o de reset recusada: remetente n\u00e3o \u00e9 administrador.")); return; }
            var status = ResetOnServer(name);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResetStatusRpc, status);
        }

        private string ResetOnServer(string name)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null ||
                string.IsNullOrWhiteSpace(name) || name.Length > 128) return Tr("Battle Pass: invalid character name.", "Passe: nome de personagem inv\u00e1lido.");
            ZNetPeer match = null;
            var local = Player.m_localPlayer;
            var matchesLocal = local != null && string.Equals(local.GetPlayerName(), name, StringComparison.OrdinalIgnoreCase);
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null || matchesLocal) return Tr("Battle Pass: multiple online characters have this name; reset canceled.", "Passe: h\u00e1 mais de um personagem conectado com esse nome; reset cancelado.");
                match = peer;
            }
            if (matchesLocal)
            {
                try { ResetLocalProgress(); return Tr("Battle Pass: progress for ", "Passe: progresso de ") + name + Tr(" was reset.", " redefinido neste mundo."); }
                catch (Exception e) { Logger.LogError(Tr("Failed to reset Battle Pass: ", "Falha ao redefinir passe: ") + e); return Tr("Battle Pass: could not reset progress: ", "Passe: n\u00e3o foi poss\u00edvel redefinir o progresso: ") + e.Message; }
            }
            if (match == null) return Tr("Battle Pass: character not found among online players.", "Passe: personagem nao encontrado entre os jogadores conectados.");
            if (pass == null) return Tr("Battle Pass: configuration unavailable; reset canceled.", "Passe: configuracao indisponivel; reset cancelado.");
            string steamId;
            if (!SteamIdFor(match, out steamId)) return Tr("Battle Pass: SteamID unavailable; reset canceled.", "Passe: SteamID indisponivel; reset cancelado.");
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
                Logger.LogInfo(Tr("Battle Pass reset requested for ", "Reset do passe solicitado para ") + name);
                return Tr("Battle Pass: claim records reset; XP reset sent to ", "Passe: registros redefinidos; reset de XP enviado a ") + name + Tr(". Application to the character has not yet been confirmed.", ". Aplicacao no personagem ainda nao confirmada.");
            }
            catch (Exception e) { Logger.LogError(Tr("Failed to reset claim records: ", "Falha ao redefinir registros: ") + e); return Tr("Battle Pass: reset failed; some records may have changed. Check the server log.", "Passe: falha no reset; alguns registros podem ter sido alterados. Confira o log do servidor."); }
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
                Logger.LogInfo(Tr("The server reset the Battle Pass progress.", "O servidor redefiniu o progresso do passe neste mundo."));
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, Tr("Battle Pass progress reset.", "Progresso do passe redefinido."));
            }
            catch (Exception e) { Logger.LogError(Tr("Could not reset the Battle Pass: ", "N\u00e3o foi poss\u00edvel redefinir o passe: ") + e); }
        }

        private void ResetLocalProgress()
        {
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null) throw new InvalidOperationException(Tr("Player or world unavailable.", "Jogador ou mundo indispon\u00edvel."));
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
                throw new InvalidDataException(Tr("Invalid Battle Pass XP.", "XP do passe inv\u00e1lido."));
            return xp;
        }

        private void AddMarketplaceXp(string[] args)
        {
            int amount;
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || pass == null || args == null || args.Length != 1 ||
                !int.TryParse(args[0], out amount) || amount <= 0)
            {
                Logger.LogWarning(Tr("Could not award Battle Pass XP: invalid player, world or amount.", "N\u00e3o foi poss\u00edvel registrar XP do passe: jogador, mundo ou quantidade inv\u00e1lida."));
                return;
            }
            try
            {
                var total = AddCharacterXp(amount);
                Logger.LogInfo(Tr("Battle Pass XP updated: ", "XP do passe atualizado: ") + total);
            }
            catch (Exception e) { Logger.LogError(Tr("Failed to award Battle Pass XP: ", "Falha ao registrar XP do passe: ") + e); }
        }
    }
}
