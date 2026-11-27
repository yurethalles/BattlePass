using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Newtonsoft.Json;
using UnityEngine;

namespace DornBattlePass
{
    public sealed partial class Plugin
    {
        private MailClaimJournal MailJournal { get { return new MailClaimJournal(Path.Combine(Paths.ConfigPath, "DornBattlePass", "resgates"), Tr); } }
        private string MailIdentity(bool vip, int level, int index)
        { return (vip ? "vip" : "free") + ":" + level + ":" + index; }
        private string ClientClaimKey(bool vip, int level, int index)
        { return MailIdentity(vip, level, index); }
        private bool SteamIdFor(ZNetPeer peer, out string id)
        {
            id = peer == null || peer.m_socket == null ? null : peer.m_socket.GetHostName();
            ulong number;
            return id != null && id.Length == 17 && ulong.TryParse(id, out number) && number >= 76561197960265728UL;
        }
        private void RequestMailClaim(Level level, bool vip)
        {
            var server = ZNet.instance == null ? null : ZNet.instance.GetServerPeer();
            if (server == null || Player.m_localPlayer == null || CurrentXp(Player.m_localPlayer) < level.requiredXp) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, "DornBP_MailClaim", level.level, vip, CurrentXp(Player.m_localPlayer));
        }
        private void OnMailClaim(long sender, int levelNumber, bool vip, long xp)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pass == null) return;
            int sent = 0, pending = 0;
            ProcessMailClaim(sender, levelNumber, vip, xp, ref sent, ref pending);
            SendClaimSummary(sender, sent, pending);
        }
        private void OnMailClaimAll(long sender, long xp)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pass == null || xp < 0) return;
            var peer = ZNet.instance.GetPeer(sender); string id;
            if (!SteamIdFor(peer, out id)) return;
            int sent = 0, pending = 0;
            var hasVip = IsVipPeer(peer);
            foreach (var level in pass.levels)
            {
                if (xp < level.requiredXp) continue;
                ProcessMailClaim(sender, level.level, false, xp, ref sent, ref pending);
                if (hasVip) ProcessMailClaim(sender, level.level, true, xp, ref sent, ref pending);
            }
            SendClaimSummary(sender, sent, pending);
        }
        private void SendClaimSummary(long sender, int sent, int pending)
        {
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, "DornBP_MailResult", Tr("Mailbox: ", "Correios: ") + sent + Tr(" sent; ", " enviado(s); ") + pending + Tr(" pending. Contact an administrator if needed.", " pendente(s). Se necessario, contate um administrador."));
            OnMailStateRequest(sender);
        }
        private void ProcessMailClaim(long sender, int levelNumber, bool vip, long xp, ref int sent, ref int pending)
        {
            var peer = ZNet.instance.GetPeer(sender); string id;
            if (!SteamIdFor(peer, out id)) return;
            var level = pass.levels.FirstOrDefault(x => x.level == levelNumber);
            var rewards = level == null ? null : vip ? level.vip : level.free;
            if (rewards == null || xp < level.requiredXp || (vip && !IsVipPeer(peer))) return;
            for (var i = 0; i < rewards.Count; i++)
            {
                var reward = rewards[i]; var identity = MailIdentity(vip, levelNumber, i);
                try
                {
                    var journal = MailJournal;
                    if (journal.IsBlocked(id, identity)) { if (!journal.IsCompleted(id, identity)) pending++; continue; }
                    var details = JsonConvert.SerializeObject(new { steamId = id, identity, player = peer.m_playerName, item = reward.prefab, reward.amount, reward.quality, utc = DateTime.UtcNow.ToString("o") });
                    if (!journal.TryReserve(id, identity, details)) { pending++; continue; }
                    SendRewardMail(id, reward, levelNumber, vip);
                    journal.MarkCompleted(id, identity);
                    OnClaimAudit(sender, levelNumber, vip, i);
                    sent++;
                }
                catch (Exception e) { pending++; Logger.LogError(Tr("Mail delivery pending for ", "Entrega de correio pendente para ") + id + ": " + e.GetType().Name); }
            }
        }
        private void RequestAllMailClaims()
        {
            var server = ZNet.instance == null ? null : ZNet.instance.GetServerPeer();
            if (!mailStateReady || pass == null || server == null || Player.m_localPlayer == null || Time.unscaledTime < claimAllCooldown) return;
            claimAllCooldown = Time.unscaledTime + 3f;
            if (claimAllButton != null) claimAllButton.interactable = false;
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, "DornBP_MailClaimAll", CurrentXp(Player.m_localPlayer));
        }
        private void SendRewardMail(string steamId, Reward reward, int level, bool vip)
        {
            var sender = string.IsNullOrWhiteSpace(mailSender.Value) ? "Battle Pass" : mailSender.Value.Trim();
            var subject = string.IsNullOrWhiteSpace(mailSubject.Value) ? Tr("Battle Pass reward", "Recompensa do passe") : mailSubject.Value.Trim();
            var template = string.IsNullOrWhiteSpace(mailMessage.Value) || mailMessage.Value == MailTemplate.DefaultEnglish
                ? Tr(MailTemplate.DefaultEnglish, MailTemplate.DefaultPortuguese) : mailMessage.Value;
            var message = MailTemplate.Format(template, level, vip ? "VIP" : Tr("free", "gratuita"));
            var itemType = Type.GetType("Marketplace.Modules.MainMarketplace.Marketplace_DataTypes+ClientMarketSendData, kg.Marketplace", true);
            var mailType = Type.GetType("Marketplace.Modules.CMS.CentralizedMailSystem_Server, kg.Marketplace", true);
            var item = Activator.CreateInstance(itemType);
            itemType.GetField("ItemPrefab").SetValue(item, reward.prefab);
            itemType.GetField("Count").SetValue(item, reward.amount);
            itemType.GetField("Price").SetValue(item, 0);
            itemType.GetField("SellerName").SetValue(item, sender);
            var category = itemType.GetField("ItemCategory"); category.SetValue(item, Enum.Parse(category.FieldType, "ALL"));
            itemType.GetField("Quality").SetValue(item, reward.quality);
            itemType.GetField("Variant").SetValue(item, 0);
            itemType.GetField("CUSTOMdata").SetValue(item, "{}");
            itemType.GetField("CrafterName").SetValue(item, sender);
            itemType.GetField("CrafterID").SetValue(item, 0L);
            itemType.GetField("DurabilityPercent").SetValue(item, (byte)100);
            itemType.GetField("Currency").SetValue(item, "");
            var attachments = Array.CreateInstance(itemType, 1); attachments.SetValue(item, 0);
            var empty = Array.CreateInstance(itemType, 0);
            var method = mailType.GetMethod("AddMail", new[] { typeof(string), typeof(string), typeof(string), typeof(string), attachments.GetType(), empty.GetType(), typeof(int) });
            if (method == null) throw new MissingMethodException(Tr("Marketplace mail API unavailable.", "API de correio do Marketplace indisponivel."));
            method.Invoke(null, new object[] { sender, subject, message, steamId, attachments, empty, mailExpiryMinutes.Value });
        }
        private void OnMailStateRequest(long sender)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pass == null) return;
            var peer = ZNet.instance.GetPeer(sender); string id;
            if (!SteamIdFor(peer, out id)) return;
            try
            {
                var blocked = new List<string>(); var pending = new List<string>(); var journal = MailJournal;
                foreach (var level in pass.levels) foreach (var vip in new[] { false, true })
                {
                    var rewards = vip ? level.vip : level.free;
                    if (rewards == null) continue;
                    for (var i = 0; i < rewards.Count; i++)
                    {
                        var identity = MailIdentity(vip, level.level, i);
                        if (journal.IsBlocked(id, identity)) { var key = ClientClaimKey(vip, level.level, i); blocked.Add(key); if (!journal.IsCompleted(id, identity)) pending.Add(key); }
                    }
                }
                ZRoutedRpc.instance.InvokeRoutedRPC(sender, "DornBP_MailState", JsonConvert.SerializeObject(new { blocked, pending }));
            }
            catch (Exception e) { Logger.LogError(Tr("Failed to retrieve claims: ", "Falha ao consultar resgates: ") + e.Message); }
        }
        private HashSet<string> mailBlocked = new HashSet<string>();
        private HashSet<string> mailPending = new HashSet<string>();
        private bool mailStateReady;
        private float nextMailSync;
        private ZRoutedRpc mailRpc;
        private sealed class MailState { public HashSet<string> blocked { get; set; } public HashSet<string> pending { get; set; } }
        private void UpdateMailState()
        {
            var server = ZNet.instance == null ? null : ZNet.instance.GetServerPeer();
            if (server == null || ZRoutedRpc.instance == null) { mailStateReady = false; mailRpc = null; return; }
            if (mailRpc != ZRoutedRpc.instance) { mailRpc = ZRoutedRpc.instance; mailStateReady = false; nextMailSync = 0; mailBlocked.Clear(); mailPending.Clear(); }
            if (Time.unscaledTime < nextMailSync) return;
            nextMailSync = Time.unscaledTime + 5f;
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, "DornBP_MailStateRequest");
        }
        private void OnMailState(long sender, string raw)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null || sender != ZNet.instance.GetServerPeer().m_uid || raw == null || raw.Length > 1048576) return;
            try { var state = JsonConvert.DeserializeObject<MailState>(raw); if (state == null || state.blocked == null || state.pending == null) return; var changed = !mailStateReady || !mailBlocked.SetEquals(state.blocked) || !mailPending.SetEquals(state.pending); mailBlocked = state.blocked; mailPending = state.pending; mailStateReady = true; if (changed) { renderedState = null; nextBadgeUpdate = 0; } }
            catch (Exception e) { Logger.LogWarning(Tr("Invalid mailbox state: ", "Estado do correio invalido: ") + e.Message); }
        }
        private void OnMailResult(long sender, string message)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null || sender != ZNet.instance.GetServerPeer().m_uid || Player.m_localPlayer == null) return;
            Player.m_localPlayer.Message(MessageHud.MessageType.Center, message);
        }
        private sealed class UnlockRequest
        {
            public string target { get; set; }
            public int level { get; set; }
            public string track { get; set; }
            public int item { get; set; }
        }
        private void UnlockMailCommand(Terminal.ConsoleEventArgs args)
        {
            int level, index;
            var count = args.Args.Length;
            if (count < 5 || !int.TryParse(args.Args[count - 3], out level) || level < 1 ||
                !int.TryParse(args.Args[count - 1], out index) || index < 1 ||
                (!string.Equals(args.Args[count - 2], "free", StringComparison.OrdinalIgnoreCase) && !string.Equals(args.Args[count - 2], "vip", StringComparison.OrdinalIgnoreCase)))
            { args.Context.AddString(Tr("Usage: bpunlock <online character name or SteamID64> <level> <free|vip> <item number>", "Uso: bpunlock <nome conectado ou SteamID64> <nivel> <free|vip> <numero do item>")); return; }
            var target = string.Join(" ", args.Args, 1, count - 4).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(target) || target.Length > 128) { args.Context.AddString(Tr("Invalid character name or SteamID.", "Personagem ou SteamID invalido.")); return; }
            var request = JsonConvert.SerializeObject(new UnlockRequest { target = target, level = level, track = args.Args[count - 2].ToLowerInvariant(), item = index });
            if (ZNet.instance == null || ZRoutedRpc.instance == null) { args.Context.AddString(Tr("Server unavailable.", "Servidor indisponivel.")); return; }
            if (ZNet.instance.IsServer()) { args.Context.AddString(UnlockPending(request)); return; }
            if (!Sync.InitialSyncDone || !Sync.IsAdmin || Sync.IsSourceOfTruth) { args.Context.AddString(Tr("Administrators only.", "Apenas administradores.")); return; }
            var server = ZNet.instance.GetServerPeer(); if (server != null) ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, "DornBP_Unlock", request);
        }
        private void OnUnlockRequest(long sender, string request)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_socket == null || !ZNet.instance.IsAdmin(peer.m_socket.GetHostName())) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResetStatusRpc, UnlockPending(request));
        }
        private string UnlockPending(string request)
        {
            try
            {
                if (pass == null || string.IsNullOrEmpty(request) || request.Length > 1024) return Tr("Invalid parameters.", "Parametros invalidos.");
                var data = JsonConvert.DeserializeObject<UnlockRequest>(request);
                if (data == null || string.IsNullOrWhiteSpace(data.target) || data.target.Length > 128 || data.level < 1 || data.item < 1 || (data.track != "free" && data.track != "vip")) return Tr("Invalid parameters.", "Parametros invalidos.");
                var entry = pass.levels.FirstOrDefault(x => x.level == data.level);
                var rewards = entry == null ? null : (data.track == "vip" ? entry.vip : entry.free);
                if (rewards == null || data.item > rewards.Count) return Tr("Item not found in that level and track.", "Item nao encontrado nesse nivel e trilha.");
                string steamId = data.target;
                ulong numeric;
                if (steamId.Length != 17 || !ulong.TryParse(steamId, out numeric))
                {
                    ZNetPeer match = null;
                    foreach (var peer in ZNet.instance.GetPeers())
                    {
                        if (peer == null || !string.Equals(peer.m_playerName, data.target, StringComparison.OrdinalIgnoreCase)) continue;
                        if (match != null) return Tr("Multiple online characters have this name; use the SteamID64.", "Mais de um personagem conectado tem esse nome; use o SteamID64.");
                        match = peer;
                    }
                    if (match == null) return Tr("Character not found online; use the SteamID64 for offline players.", "Personagem nao encontrado entre os conectados; para jogador offline use o SteamID64.");
                    if (!SteamIdFor(match, out steamId)) return Tr("Could not identify the character SteamID.", "Nao foi possivel identificar o SteamID do personagem.");
                }
                var success = MailJournal.ReleasePending(steamId, MailIdentity(data.track == "vip", data.level, data.item - 1));
                return success ? Tr("Pending claim unlocked for ", "Pendencia liberada para ") + data.target + Tr(". The player can try again.", ". O jogador pode tentar novamente.") : Tr("Pending claim not found; completed deliveries cannot be unlocked with this command.", "Pendencia nao encontrada; itens enviados nao podem ser liberados por este comando.");
            }
            catch (Exception e) { return Tr("Failed to unlock pending claim: ", "Falha ao liberar pendencia: ") + e.Message; }
        }

    }
}
