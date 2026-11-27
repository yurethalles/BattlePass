using System;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace DornBattlePass
{
    public sealed partial class Plugin
    {
        private bool vipFileInitialized;
        private void EnsureServerVipFile()
        {
            if (vipFileInitialized || ZNet.instance == null || !ZNet.instance.IsServer()) return;
            try
            {
                var directory = Path.Combine(Paths.ConfigPath, "DornBattlePass");
                var path = Path.Combine(directory, "vips.txt");
                Directory.CreateDirectory(directory);
                if (!File.Exists(path))
                {
                    try
                    {
                        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                        using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false)))
                            writer.WriteLine(Tr("# One SteamID64 per line. Example: 76561198000000000", "# Um SteamID64 por linha. Exemplo: 76561198000000000"));
                        Logger.LogInfo(Tr("VIP list created at ", "Lista VIP criada em ") + path);
                    }
                    catch (IOException) { if (!File.Exists(path)) throw; }
                }
                vipFileInitialized = true;
            }
            catch (Exception e)
            {
                Logger.LogError(Tr("Could not create VIP list: ", "Nao foi possivel criar a lista VIP: ") + e.Message);
                vipFileInitialized = true;
            }
        }

        private bool vipAuthorized;
        private bool vipStatusKnown;
        private long vipServerUid;
        private ZRoutedRpc vipRpc;
        private float nextVipCheck;
        private void UpdateVipStatus()
        {
            var net = ZNet.instance;
            var server = net == null || net.IsServer() ? null : net.GetServerPeer();
            var rpc = ZRoutedRpc.instance;
            if (server == null || rpc == null)
            {
                if (vipStatusKnown || vipAuthorized) { vipStatusKnown = false; vipAuthorized = false; renderedState = null; nextBadgeUpdate = 0; }
                vipRpc = null; vipServerUid = 0; nextVipCheck = 0;
                return;
            }
            if (vipRpc != rpc || vipServerUid != server.m_uid)
            {
                vipRpc = rpc; vipServerUid = server.m_uid; vipAuthorized = false; vipStatusKnown = false;
                nextVipCheck = 0; renderedState = null; nextBadgeUpdate = 0;
            }
            if (Time.unscaledTime < nextVipCheck) return;
            nextVipCheck = Time.unscaledTime + 5f;
            rpc.InvokeRoutedRPC(server.m_uid, "DornBP_VipStatusRequest");
        }

        private bool IsVipPeer(ZNetPeer peer)
        {
            if (peer == null || peer.m_socket == null) return false;
            try
            {
                var host = peer.m_socket.GetHostName();
                ulong id;
                var path = Path.Combine(Paths.ConfigPath, "DornBattlePass", "vips.txt");
                return host != null && host.Length == 17 && ulong.TryParse(host, out id) &&
                    id >= 76561197960265728UL && File.Exists(path) &&
                    File.ReadLines(path).Any(line => string.Equals(line.Trim(), host, StringComparison.Ordinal));
            }
            catch (Exception e) { Logger.LogError(Tr("Failed to read VIP list: ", "Falha ao consultar lista VIP: ") + e.Message); return false; }
        }

        private void OnVipStatusRequest(long sender)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, "DornBP_VipStatusResult", IsVipPeer(peer));
        }

        private void OnVipStatusResult(long sender, bool allowed)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null || sender != ZNet.instance.GetServerPeer().m_uid) return;
            if (!vipStatusKnown || vipAuthorized != allowed) { renderedState = null; nextBadgeUpdate = 0; }
            vipStatusKnown = true;
            vipAuthorized = allowed;
        }

    }
}
