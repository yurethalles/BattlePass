# Dorn Battle Pass

A Battle Pass for Valheim dedicated servers using Marketplace, with free and VIP tracks, XP progression, and rewards delivered through the Marketplace mailbox. Install Dorn Battle Pass and Marketplace on the server and every client.

The Battle Pass shortcut is hidden when hosting or playing a local world; it is available when connected to a server.

## How it works

Players earn XP from Marketplace quest rewards or dialogue commands. Reaching a level's cumulative XP unlocks its free rewards and, for authorized players, VIP rewards. Open the inventory to release the cursor, then click the draggable Battle Pass icon near the food display.

The interface shows progress and both reward tracks. Use the carousel to browse levels, **View all** to inspect multiple rewards, and **Claim all** to send all available rewards to the mailbox. Each reward item is sent as a separate mail. The icon badge counts claimable items and excludes VIP rewards for players without VIP access.

## Language

Clients automatically use the language selected in Valheim: Portuguese and Brazilian Portuguese use the embedded Portuguese translation, and other languages use English. Reopen the pass after changing the game language. Names and text customized by the administrator in configuration files are not translated automatically.

A dedicated server uses English by default. To use Portuguese for server-generated messages, mail and Discord audit cards, configure the following option in `BepInEx/config/Dorn.battlepass.cfg` on the server:

```ini
[General]
Language = Portuguese
```

Use `English` for English server messages. Server-generated command responses use the server's language.

## Pass configuration

The server creates `BepInEx/config/DornBattlePass/passe.json` if it does not exist. The default pass has 100 levels. The first ten have varied rewards; levels 11 through 100 each require 1,000 additional XP and award default coins on both tracks. Adjust these values for your server.

```json
{
  "name": "Server Battle Pass",
  "subtitle": "CURRENT SEASON",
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

`level` is the sequential level number; `requiredXp` is cumulative XP; `prefab` is the item identifier; `amount` is the item count; and `quality` is its quality. Both tracks can contain multiple rewards. Levels must be sequential and XP requirements must increase. Verify prefabs from other mods before using them.

ServerSync distributes the pass configuration to clients. Existing files are not overwritten automatically. Do not reorder published reward items: claim records identify each item by its position in the track.

## VIP access

Add authorized SteamID64 values to `BepInEx/config/DornBattlePass/vips.txt` on the server, one per line. Lines beginning with `#` are comments. The server checks the list to enable the VIP track and checks again when a player requests a reward. Steam is supported; crossplay is not.

## Marketplace XP

Use `BattlePass_XP: 100` as a quest reward to grant 100 XP. The amount can be changed in the quest configuration. The mod also registers the dialogue command `BattlePass_XP`, usable as `Command: BattlePass_XP, 100` in a dialogue option.

A dialogue without conditions can grant XP on every click. Set up appropriate conditions or quest flow for your server.

## Administrator commands

Use these commands in the F5 console as an administrator. Character names may contain spaces.

### Add XP

```text
bpaddxp 500 Character Name
```

Adds 500 XP to an online character. The amount must be positive.

### Reset the pass

```text
bpreset Character Name
```

Archives the player's claim records for the current configuration and requests an XP reset for the online character. The server does not confirm that the client applied the XP reset. Previously delivered items and mail are not removed; rewards can be claimed again after a reset.

### Unlock a pending delivery

```text
bpunlock Character Name 2 vip 1
bpunlock 76561198000000000 2 free 1
```

The format is `bpunlock <online character name or SteamID64> <level> <free|vip> <item number>`. The item number is its position in the track's reward list, starting at 1. Use SteamID64 for offline players or duplicate names.

If the server fails during delivery, an item can remain pending and blocked. **Check whether the Marketplace mail was created before unlocking it.** Unlock only if it was not delivered; unlocking an already delivered item can result in a duplicate. The command does not unlock completed deliveries.

## Mail and audit

Claim records are stored on the server in `BepInEx/config/DornBattlePass/resgates/<SteamID64>/`. They identify the track, level, and item position. Starting a new server with new characters and files also starts with new claim records.

In the server's `BepInEx/config/Dorn.battlepass.cfg`, configure `Sender`, `Subject`, `Message`, and `ExpiryMinutes` under `[Mail]`. Use `{level}` and `{track}` in `Message`; they are replaced with the reward's level and track. The default expiry is 43,200 minutes, or 30 days. A customized message is sent as written, while the default message follows the server language.

To receive Discord cards, configure `DiscordWebhook` under `[Audit]` **on the server**. The default is empty, which disables Discord delivery until you enter your own webhook URL. Keep the URL private. Local history is stored in `BepInEx/config/DornBattlePass/auditoria/resgates.jsonl`; Discord delivery errors go to `erros.log` in the same directory. Repeated claims are highlighted, but audit cards do not prove that an item was saved to the character.

## Limitations

XP is stored on the character and reported by the client when claiming rewards; the server does not validate its origin. ServerCharacters can store the profile on the server, but Marketplace mail and Battle Pass claim records are not a single transaction. A failure can require administrator review. Back up data and test the integration on a dedicated server before using it with players.
