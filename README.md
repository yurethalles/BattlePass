# Dorn Battle Pass

Passe de batalha para servidores Valheim com o Marketplace, com trilhas gratuita e VIP, progresso por XP e recompensas entregues no correio do jogo. O Dorn Battle Pass e o Marketplace devem estar instalados no servidor dedicado e nos clientes.

## Como funciona

O jogador recebe XP por recompensas de missão do Marketplace. Ao atingir o XP acumulado de um nível, pode resgatar os itens disponíveis da trilha gratuita e, se tiver acesso, da VIP. O ícone do passe aparece próximo ao quadro de comidas; abra o inventário para liberar o cursor e clique nele. O ícone pode ser arrastado.

A interface mostra o progresso, as duas trilhas e as recompensas de cada nível. Use o carrossel para navegar, **Ver todos** para inspecionar uma lista maior e **Resgatar todos** para enviar ao correio as recompensas disponíveis. Cada item é enviado em um correio separado. O indicador no ícone conta itens disponíveis; itens VIP só são contados para jogadores autorizados.

## Configuração do passe

O servidor cria `BepInEx/config/DornBattlePass/passe.json` quando o arquivo não existe. O exemplo padrão contém **100 níveis**. Os dez primeiros possuem recompensas variadas; do nível 11 ao 100, cada nível exige mais 1.000 XP, com recompensas padrão em moedas nas duas trilhas. Edite os valores para sua economia.

```json
{
  "name": "Passe do Servidor",
  "subtitle": "TEMPORADA ATUAL",
  "levels": [
    {
      "level": 1,
      "requiredXp": 100,
      "free": [{ "prefab": "Coins", "amount": 50, "quality": 1 }],
      "vip": [{ "prefab": "Ruby", "amount": 2, "quality": 1 }]
    }
  ]
}
```

`level` é o número sequencial; `requiredXp`, o XP total necessário; `prefab`, o identificador do item; `amount`, a quantidade; e `quality`, a qualidade. As listas `free` e `vip` podem conter vários itens. Níveis devem ser sequenciais e o XP exigido deve crescer. Confirme os prefabs de itens de outros mods antes de usá-los.

O servidor sincroniza a configuração com os clientes. Um arquivo existente não é substituído automaticamente pelo exemplo atualizado. Não reordene itens de níveis já publicados: o registro de resgate usa a posição do item na lista.

## Acesso VIP

Adicione os SteamID64 autorizados em `BepInEx/config/DornBattlePass/vips.txt` no servidor, um por linha. Linhas iniciadas por `#` são comentários. O servidor consulta a lista para liberar a trilha e verifica novamente o acesso ao receber o pedido de resgate. Esta integração foi feita para Steam; crossplay não é suportado.

## XP pelo Marketplace

Em uma recompensa de missão, use `BattlePass_XP: 100` para conceder 100 XP. O valor pode ser alterado na configuração da missão. O mod também registra o comando de diálogo `BattlePass_XP`, que pode ser usado como `Command: BattlePass_XP, 100` em uma opção de diálogo.

Um diálogo sem condições pode conceder XP a cada clique. Configure as condições ou o fluxo da missão de acordo com as regras do servidor.

## Comandos administrativos

Use os comandos no console F5 como administrador. Nomes podem conter espaços.

### Adicionar XP

```text
bpaddxp 500 Nome do Personagem
```

Adiciona 500 XP ao personagem conectado. A quantidade deve ser positiva.

### Redefinir o passe

```text
bpreset Nome do Personagem
```

Arquiva os registros de resgate da configuração atual no servidor e solicita o reset de XP ao personagem conectado. A aplicação do XP no cliente não é confirmada ao administrador. Itens e correios já entregues não são removidos; depois do reset, as recompensas podem ser obtidas novamente.

### Liberar uma entrega pendente

```text
bpunlock Nome do Personagem 2 vip 1
bpunlock 76561198000000000 2 free 1
```

O formato é `bpunlock <nome ou SteamID64> <nível> <free|vip> <número do item>`. O número do item é sua posição na lista da trilha, começando em 1. Para jogador offline ou nomes duplicados, use o SteamID64.

Se o servidor falhar durante o envio ao Marketplace, o item pode ficar pendente e bloqueado. **Confira primeiro se o correio foi criado**; libere a pendência somente se ele não existir. Liberar um envio que já chegou ao jogador pode permitir uma segunda entrega. O comando não libera itens marcados como concluídos.

## Correio e auditoria

Os registros de resgate ficam em `BepInEx/config/DornBattlePass/resgates/<SteamID64>/` no servidor. Eles identificam trilha, nível e posição do item. Ao começar uma nova temporada com personagens e arquivos novos, os registros também começam vazios.

No `BepInEx/config/Dorn.battlepass.cfg` do servidor, a seção `[Correio]` permite ajustar `Remetente`, `Assunto` e `ExpiracaoMinutos`. O padrão de expiração é 43.200 minutos, ou 30 dias. A mensagem é gerada com o nível e a trilha.

Para receber cards no Discord, configure `DiscordWebhook` na seção `[Auditoria]` do mesmo arquivo **no servidor**. Mantenha a URL privada. O histórico local fica em `BepInEx/config/DornBattlePass/auditoria/resgates.jsonl`; falhas de envio ao Discord ficam em `erros.log`. Os cards destacam registros repetidos, mas não comprovam que um item foi salvo no personagem.

## Limitações

O XP fica no personagem e é informado pelo cliente ao solicitar resgates; o servidor não valida sua origem. O ServerCharacters pode guardar o perfil no servidor, mas a entrega do correio e o registro do passe não formam uma transação única. Uma falha pode exigir análise administrativa. Faça backup e teste a integração em servidor dedicado antes de utilizá-la com jogadores.
