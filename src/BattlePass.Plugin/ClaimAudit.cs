using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Net;
using System.Threading.Tasks;
using BepInEx.Configuration;
using BepInEx;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DornBattlePass
{
    public sealed partial class Plugin
    {
        private ConfigEntry<string> auditWebhook;
        private readonly HashSet<string> auditedClaims = new HashSet<string>(StringComparer.Ordinal);
        private bool auditLoaded;
        private string AuditDirectory { get { return Path.Combine(Paths.ConfigPath, "DornBattlePass", "auditoria"); } }
        private string AuditPath { get { return Path.Combine(AuditDirectory, "resgates.jsonl"); } }

        private void OnClaimAudit(long sender, int level, bool vip, int index)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pass == null) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_socket == null) return;
            var steamId = peer.m_socket.GetHostName();
            ulong id;
            if (steamId == null || steamId.Length != 17 || !ulong.TryParse(steamId, out id) || id < 76561197960265728UL) return;
            var entry = pass.levels.Find(item => item.level == level);
            var rewards = entry == null ? null : (vip ? entry.vip : entry.free);
            if (rewards == null || index < 0 || index >= rewards.Count) return;
            var reward = rewards[index];
            var character = peer.m_playerName ?? "";
            var track = vip ? "vip" : "free";
            var key = JsonConvert.SerializeObject(new[] { steamId, track, level.ToString(), index.ToString() });
            try
            {
                Directory.CreateDirectory(AuditDirectory);
                if (!auditLoaded)
                {
                    if (File.Exists(AuditPath))
                        foreach (var line in File.ReadLines(AuditPath))
                        {
                            try { var obj = JObject.Parse(line); var oldKey = (string)obj["key"]; if (!string.IsNullOrEmpty(oldKey)) auditedClaims.Add(oldKey); }
                            catch (JsonException) { }
                        }
                    auditLoaded = true;
                }
                var repeated = auditedClaims.Contains(key);
                var record = new { timestampUtc = DateTime.UtcNow.ToString("o"), key, steamId, character, track, level, itemIndex = index, prefab = reward.prefab, amount = reward.amount, quality = reward.quality, repeated, source = "server_mail" };
                using (var stream = new FileStream(AuditPath, FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) { writer.WriteLine(JsonConvert.SerializeObject(record)); writer.Flush(); stream.Flush(true); }
                auditedClaims.Add(key);
                var webhook = auditWebhook == null ? "" : auditWebhook.Value.Trim();
                if (!string.IsNullOrEmpty(webhook))
                {
                    Uri uri;
                    if (!Uri.TryCreate(webhook, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                        !(string.Equals(uri.Host, "discord.com", StringComparison.OrdinalIgnoreCase) || string.Equals(uri.Host, "discordapp.com", StringComparison.OrdinalIgnoreCase)) ||
                        !uri.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal))
                        WriteAuditFailure(Tr("Invalid Discord webhook.", "Webhook Discord invalido."));
                    else
                    {
                        var payload = JsonConvert.SerializeObject(new {
                            allowed_mentions = new { parse = new string[0] },
                            embeds = new[] { new {
                                title = repeated ? Tr("Repeated claim", "Resgate repetido") : Tr("Reward claimed", "Recompensa resgatada"),
                                description = repeated ? Tr("The same reward has been claimed again.", "O mesmo item deste nível foi resgatado novamente.") : Tr("The player claimed a Battle Pass reward.", "O jogador resgatou uma recompensa do passe."),
                                color = repeated ? 15158332 : 3066993,
                                timestamp = DateTime.UtcNow.ToString("o"),
                                fields = new[] {
                                    new { name = Tr("Character", "Personagem"), value = LimitAuditText(character, 200), inline = false },
                                    new { name = "SteamID", value = steamId, inline = false },
                                    new { name = Tr("Track", "Trilha"), value = track, inline = true },
                                    new { name = Tr("Level", "Nível"), value = level.ToString(), inline = true },
                                    new { name = "Item", value = index.ToString(), inline = true },
                                    new { name = Tr("Reward", "Recompensa"), value = reward.amount + "x " + LimitAuditText(reward.prefab, 200), inline = false },
                                    new { name = Tr("Repeated", "Repetido"), value = repeated ? Tr("Yes", "Sim") : Tr("No", "Não"), inline = true }
                                }
                            } }
                        });
                        Task.Run(() => SendAuditWebhook(uri, payload));
                    }
                }
            }
            catch (Exception e)
            {
                try { Directory.CreateDirectory(AuditDirectory); File.AppendAllText(Path.Combine(AuditDirectory, "erros.log"), DateTime.UtcNow.ToString("o") + Tr(" Failed to write event: ", " Falha ao gravar evento: ") + e.GetType().Name + Environment.NewLine); }
                catch { }
            }
        }
        private static string LimitAuditText(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "-";
            return value.Length <= max ? value : value.Substring(0, max);
        }

        private void SendAuditWebhook(Uri uri, string payload)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.Method = "POST"; request.ContentType = "application/json";
                request.Timeout = 10000; request.ReadWriteTimeout = 10000; request.AllowAutoRedirect = false;
                var bytes = Encoding.UTF8.GetBytes(payload);
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse()) { }
            }
            catch (Exception e) { WriteAuditFailure(Tr("Failed to send to Discord: ", "Falha ao enviar ao Discord: ") + e.GetType().Name); }
        }

        private void WriteAuditFailure(string message)
        {
            try
            {
                Directory.CreateDirectory(AuditDirectory);
                File.AppendAllText(Path.Combine(AuditDirectory, "erros.log"), DateTime.UtcNow.ToString("o") + " " + message + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
