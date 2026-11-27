# Passe Glitnir — trabalho em andamento

O objetivo é um passe com trilhas gratuita e VIP, progresso independente em cada servidor e XP proveniente das missões do Marketplace. O arquivo `config/passe.exemplo.json` mostra o formato inicial das recompensas: `requiredXp` é o XP acumulado necessário, `prefab` é o identificador interno do item, `amount` é a quantidade e `quality` é a qualidade. Itens de mods precisam ter seus prefabs conferidos no jogo.

O acesso VIP será definido no servidor por uma lista de SteamID64, um por linha, como em `config/vips.exemplo.txt`. Cada servidor terá sua própria lista. A leitura e a validação sintática da lista foram implementadas nas regras iniciais; a integração para identificar o jogador conectado ainda precisa ser implementada.

## Estado atual

O projeto contém regras iniciais independentes do jogo e um protótipo BepInEx que registra a recompensa `BattlePass_XP` e grava XP nos dados do personagem, associado ao identificador do mundo. O nome da temporada é apenas texto visual e não reinicia o progresso. O protótipo não foi testado no jogo e **não está pronto para uso**. Foi implementado o resgate experimental da trilha gratuita, com registro por item no personagem. A trilha VIP ainda não tem resgate ou autorização. A leitura do identificador do mundo em clientes conectados e o resgate de itens precisam ser validados em jogo. O armazenamento anterior baseado em arquivos no servidor é experimental e não está conectado ao plugin.

O comando experimental `bpreset <nome do personagem>` solicita ao servidor que zere o XP e os resgates do personagem conectado naquele mundo. Aceita nomes com espaços e ignora diferenças entre maiúsculas e minúsculas; em caso de nomes duplicados o servidor cancela a solicitação. O servidor confere a lista de administradores; o cliente aceita apenas a mensagem do servidor. Ainda não suporta jogador offline, não confirma aplicação no personagem e precisa ser testado em multiplayer. O reset não remove itens já entregues. O personagem precisa ser salvo normalmente para persistir o reset.

O protótipo lê `BepInEx/config/GlitnirBattlePass/passe.json` no servidor e tenta sincronizá-lo com ServerSync. A tecla F7 abre uma interface experimental para visualizar o XP e os itens configurados. Copie o exemplo `config/passe.exemplo.json` para essa localização antes dos testes. A sincronização e a interface ainda não foram verificadas em sessão multiplayer. A compilação atual referencia `ServerSync.dll` do projeto PoVLevelbound e precisa dessa dependência disponível em tempo de execução.

Como o progresso é gravado no personagem e a recompensa do Marketplace é acionada no cliente, esses dados podem ser alterados por jogadores com controle do próprio cliente. Não há validação segura contra manipulação no protótipo.

O projeto de regras usa .NET 10 provisoriamente para desenvolvimento local; não representa a versão de runtime final do plugin Valheim.

## Compilar o prot?tipo

Execute `dotnet msbuild src/BattlePass.Plugin/BattlePass.Plugin.csproj /p:Configuration=Release`.
Os caminhos de Valheim e BepInEx podem ser informados pelas propriedades MSBuild `ValheimManaged` e `BepInExCore`.
Instale `GlitnirBattlePass.dll` e `ServerSync.dll` geradas em `src/BattlePass.Plugin/bin/Release/` na mesma pasta do plugin em `BepInEx/plugins`, tanto no servidor quanto nos clientes. O Marketplace continua sendo depend?ncia obrigat?ria.

Antes de usar com jogadores, valide com dois clientes: receber o JSON do servidor apesar de um JSON local diferente, receber altera??es v?lidas sem reiniciar, preservar a configura??o ap?s um JSON inv?lido e trocar entre servidores com passes diferentes sem manter o passe da sess?o anterior. Esses cen?rios ainda n?o foram testados no jogo.
