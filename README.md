# Passe Glitnir — trabalho em andamento

O objetivo é um passe com trilhas gratuita e VIP, progresso independente em cada servidor e XP proveniente das missões do Marketplace. O arquivo `config/passe.exemplo.json` mostra o formato inicial das recompensas: `requiredXp` é o XP acumulado necessário, `prefab` é o identificador interno do item, `amount` é a quantidade e `quality` é a qualidade. Itens de mods precisam ter seus prefabs conferidos no jogo.

O acesso VIP será definido no servidor por uma lista de SteamID64, um por linha, como em `config/vips.exemplo.txt`. Cada servidor terá sua própria lista. A leitura e a validação sintática da lista foram implementadas nas regras iniciais; a integração para identificar o jogador conectado ainda precisa ser implementada.

## Estado atual

O projeto contém apenas regras iniciais independentes do jogo e um exemplo de configuração. Ainda não é um plugin BepInEx instalável. Faltam integração com Marketplace e Valheim, interface, armazenamento por servidor, autorização VIP, entrega de itens, persistência de resgates e testes no jogo. A API de recompensa do Marketplace é executada no cliente; a implementação precisa avaliar como verificar solicitações no servidor, sem presumir que o cliente seja confiável.

O projeto de regras usa .NET 10 provisoriamente para desenvolvimento local; não representa a versão de runtime final do plugin Valheim.
