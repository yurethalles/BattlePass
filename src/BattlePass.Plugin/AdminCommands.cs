using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace DornBattlePass
{
    public sealed partial class Plugin
    {
        private const string AddXpRequestRpc = "DornBattlePass_AddXpRequest";
        private const string AddXpApplyRpc = "DornBattlePass_AddXpApply";

        private void AddXpCommand(Terminal.ConsoleEventArgs args)
        {
            int amount;
            if (args.Args.Length < 3 || !int.TryParse(args.Args[1], out amount) || amount <= 0)
            { args.Context.AddString("Uso: bpaddxp <quantidade positiva> <nome do personagem conectado>"); return; }
            var name = string.Join(" ", args.Args, 2, args.Args.Length - 2).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            { args.Context.AddString("Passe: nome de personagem inválido."); return; }
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            { args.Context.AddString("Passe: entre em um mundo antes de usar o comando."); return; }
            RegisterRpcs();
            if (ZNet.instance.IsServer()) { args.Context.AddString(AddXpOnServer(name, amount)); return; }
            if (!Sync.InitialSyncDone || Sync.IsSourceOfTruth || !Sync.IsAdmin)
            { args.Context.AddString("Passe: comando restrito a administradores validados pelo servidor."); return; }
            var server = ZNet.instance.GetServerPeer();
            if (server == null) { args.Context.AddString("Passe: servidor indisponível."); return; }
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, AddXpRequestRpc, name, amount);
            args.Context.AddString("Passe: solicitação de XP enviada ao servidor.");
        }

        private void OnAddXpRequest(long sender, string name, int amount)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_socket == null || !ZNet.instance.IsAdmin(peer.m_socket.GetHostName()))
            { Logger.LogWarning("Solicitação de XP recusada: remetente não é administrador."); return; }
            var status = AddXpOnServer(name, amount);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResetStatusRpc, status);
        }

        private string AddXpOnServer(string name, int amount)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null ||
                amount <= 0 || string.IsNullOrWhiteSpace(name) || name.Length > 128)
                return "Passe: nome ou quantidade inválidos.";
            ZNetPeer match = null;
            var local = Player.m_localPlayer;
            var matchesLocal = local != null && string.Equals(local.GetPlayerName(), name, StringComparison.OrdinalIgnoreCase);
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null || matchesLocal) return "Passe: nome duplicado entre personagens conectados; operação cancelada.";
                match = peer;
            }
            if (matchesLocal)
            {
                try { return "Passe: " + name + " recebeu " + amount + " XP. Total: " + AddCharacterXp(amount) + "."; }
                catch (Exception e) { Logger.LogError(e); return "Passe: não foi possível adicionar XP: " + e.Message; }
            }
            if (match == null) return "Passe: personagem não encontrado entre os jogadores conectados.";
            ZRoutedRpc.instance.InvokeRoutedRPC(match.m_uid, AddXpApplyRpc, amount);
            Logger.LogInfo("Administrador solicitou +" + amount + " XP para " + name);
            return "Passe: +" + amount + " XP enviado a " + name + ". Aplicação no personagem ainda não confirmada.";
        }

        private void OnAddXpApply(long sender, int amount)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null ||
                sender != ZNet.instance.GetServerPeer().m_uid || amount <= 0) return;
            try
            {
                var total = AddCharacterXp(amount);
                var message = "Passe: recebeu " + amount + " XP do administrador. Total: " + total + ".";
                Logger.LogInfo(message);
                if (Console.instance != null) Console.instance.AddString(message);
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "+" + amount + " XP do passe");
            }
            catch (Exception e) { Logger.LogError("Falha ao aplicar XP administrativo: " + e); }
        }

        private long AddCharacterXp(int amount)
        {
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || pass == null || amount <= 0)
                throw new InvalidOperationException("Jogador ou configuração do passe indisponível.");
            var current = CurrentXp(player);
            var total = checked(current + amount);
            player.m_customData[DataKey] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return total;
        }
    }
}
