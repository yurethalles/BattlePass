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
            { args.Context.AddString(Tr("Usage: bpaddxp <positive amount> <online character name>", "Uso: bpaddxp <quantidade positiva> <nome do personagem conectado>")); return; }
            var name = string.Join(" ", args.Args, 2, args.Args.Length - 2).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            { args.Context.AddString(Tr("Battle Pass: invalid character name.", "Passe: nome de personagem inv\u00e1lido.")); return; }
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            { args.Context.AddString(Tr("Battle Pass: join a world before using this command.", "Passe: entre em um mundo antes de usar o comando.")); return; }
            RegisterRpcs();
            if (ZNet.instance.IsServer()) { args.Context.AddString(AddXpOnServer(name, amount)); return; }
            if (!Sync.InitialSyncDone || Sync.IsSourceOfTruth || !Sync.IsAdmin)
            { args.Context.AddString(Tr("Battle Pass: command restricted to server-validated administrators.", "Passe: comando restrito a administradores validados pelo servidor.")); return; }
            var server = ZNet.instance.GetServerPeer();
            if (server == null) { args.Context.AddString(Tr("Battle Pass: server unavailable.", "Passe: servidor indispon\u00edvel.")); return; }
            ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, AddXpRequestRpc, name, amount);
            args.Context.AddString(Tr("Battle Pass: XP request sent to server.", "Passe: solicita\u00e7\u00e3o de XP enviada ao servidor."));
        }

        private void OnAddXpRequest(long sender, string name, int amount)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_socket == null || !ZNet.instance.IsAdmin(peer.m_socket.GetHostName()))
            { Logger.LogWarning(Tr("XP request rejected: sender is not an administrator.", "Solicita\u00e7\u00e3o de XP recusada: remetente n\u00e3o \u00e9 administrador.")); return; }
            var status = AddXpOnServer(name, amount);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResetStatusRpc, status);
        }

        private string AddXpOnServer(string name, int amount)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null ||
                amount <= 0 || string.IsNullOrWhiteSpace(name) || name.Length > 128)
                return Tr("Battle Pass: invalid name or amount.", "Passe: nome ou quantidade inv\u00e1lidos.");
            ZNetPeer match = null;
            var local = Player.m_localPlayer;
            var matchesLocal = local != null && string.Equals(local.GetPlayerName(), name, StringComparison.OrdinalIgnoreCase);
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null || matchesLocal) return Tr("Battle Pass: duplicate online character name; operation canceled.", "Passe: nome duplicado entre personagens conectados; opera\u00e7\u00e3o cancelada.");
                match = peer;
            }
            if (matchesLocal)
            {
                try { return Tr("Battle Pass: ", "Passe: ") + name + Tr(" received ", " recebeu ") + amount + Tr(" XP. Total: ", " XP. Total: ") + AddCharacterXp(amount) + "."; }
                catch (Exception e) { Logger.LogError(e); return Tr("Battle Pass: could not add XP: ", "Passe: n\u00e3o foi poss\u00edvel adicionar XP: ") + e.Message; }
            }
            if (match == null) return Tr("Battle Pass: character not found among online players.", "Passe: personagem n\u00e3o encontrado entre os jogadores conectados.");
            ZRoutedRpc.instance.InvokeRoutedRPC(match.m_uid, AddXpApplyRpc, amount);
            Logger.LogInfo(Tr("Administrator requested +", "Administrador solicitou +") + amount + Tr(" XP for ", " XP para ") + name);
            return Tr("Battle Pass: +", "Passe: +") + amount + Tr(" XP sent to ", " XP enviado a ") + name + Tr(". Application to the character has not yet been confirmed.", ". Aplica\u00e7\u00e3o no personagem ainda n\u00e3o confirmada.");
        }

        private void OnAddXpApply(long sender, int amount)
        {
            if (ZNet.instance == null || ZNet.instance.GetServerPeer() == null ||
                sender != ZNet.instance.GetServerPeer().m_uid || amount <= 0) return;
            try
            {
                var total = AddCharacterXp(amount);
                var message = Tr("Battle Pass: received ", "Passe: recebeu ") + amount + Tr(" XP from the administrator. Total: ", " XP do administrador. Total: ") + total + ".";
                Logger.LogInfo(message);
                if (Console.instance != null) Console.instance.AddString(message);
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "+" + amount + Tr(" Battle Pass XP", " XP do passe"));
            }
            catch (Exception e) { Logger.LogError(Tr("Failed to apply administrator XP: ", "Falha ao aplicar XP administrativo: ") + e); }
        }

        private long AddCharacterXp(int amount)
        {
            var player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || pass == null || amount <= 0)
                throw new InvalidOperationException(Tr("Player or Battle Pass configuration unavailable.", "Jogador ou configura\u00e7\u00e3o do passe indispon\u00edvel."));
            var current = CurrentXp(player);
            var total = checked(current + amount);
            player.m_customData[DataKey] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return total;
        }
    }
}
