# Changes from the original server

Everything this repository changes compared with the original DDTank 4.1 server and client: gameplay changes,
new admin features, and the bugs I found while playing and asked Claude to fix. How to run the server is in
the [README](README.md).

## Gameplay changes

These are deliberate changes from the original game.

### Options on the admin site (Cấu hình)

Each one can be switched on or off on the admin site's **Cấu hình** page, and applies to the running server at
once.

| Option | What it does | Default |
|---|---|---|
| `StrengthenAlwaysSucceed` | Strengthening (cường hoá) always succeeds. | on |
| `ItemAdvanceAlwaysSucceed` | Đá tăng bậc always succeeds. | off |
| `WishBeadAlwaysSucceed` | Châu báu chúc phúc always succeeds. | off |
| `CardResetAlwaysMax` | Tẩy điểm thẻ bài always rolls the highest value. | off |
| `TexpNoDailyLimit` | No daily Tu luyện limit. | off |
| `FreeMatchCountsAsGuildWar` | Every free match, even played alone, counts as a guild war for quests and guild tasks. | off |
| `SkipCheckCode` | The anti-bot captcha ("pick the number") never shows. It used to appear now and then when starting a ranked match, moving items into the store or disbanding a guild. | off |
| `BotMatchIgnoreAimTime` | In matches against bots, the time spent aiming does not delay your next turn (bots never paid it). | off |

The same page also has settings with a value. They apply to the running server at once too:

| Setting | What it does | Default |
|---|---|---|
| Kinh nghiệm / Vàng / Cống hiến hội | EXP, gold and guild contribution rates (x1 = normal, x2 = double), all day, every day, on every game server. Saved in the `Rate` table of `Project_Player34` (the one the game reads), replacing any timed rate of that kind. | x1 |
| `StrengthenRatePercent` | Strengthening (cường hoá) success chance in percent of the normal chance (200 = twice as likely). Has no effect while `StrengthenAlwaysSucceed` is on. | 100 |
| `DropLuckPercent` | Boxes and items dropped in battles: 0 = normal odds, 100 = every item of the box or drop list equally likely, so rare items come more often. | 0 |
| VIP cho nhân vật | Gives a character a VIP level (1-9) for a number of days (93 or more: gold VIP), or removes it (level 0). The VIP EXP is set to the start of the level (`VIPExpForEachLv`). A character that is online is logged out for a few seconds first, as the game server would otherwise save over the change. | |

### Accounts and new characters

- **Sign up with a username and a password only:** "Đăng ký nhanh" on the login page no longer asks for an
  email, a password confirmation or a captcha, and logs straight in after signing up.
- **"Người Chơi Cũ" (old player) on the character creation screen:** next to "Tân Thủ" (new player, as
  before). An old player's character skips the newbie guide and the newbie quests that unlock fight items
  (the "Tranh đoạt báu vật" chain: +2, 3 tia, +1, máy bay, +10% to +50% damage...). Those quests count as
  done, with their EXP, gold and gifts, so the character starts around level 4 (with the default EXP rate) with every fight item unlocked.
  In the original client the only visible button skipped the intro tutorial and nothing else.

### Battles and bots

- **Bot matches start right away:** `AutoBotWaitSeconds` is 0 in `Fighting.Service/App.config`. The original
  waited about 20 seconds for real players before falling back to a bot.
- **How many bots:** in the PvP room, the host chooses with the **"Đấu với: N bot"** button how many bots
  (1-4) matchmaking falls back to.
- **The player always takes the first turn** against bots.
- **Bots have your full Attack** (the original gave them half). Attack slows turns (+1 delay per 10 Attack), so
  with half Attack a bot got about one extra turn every three of yours.
- **Every bot looks different:** random gender, outfit (hat, glasses, hair, makeup, clothes, face, costume,
  wings) and weapon, all from items the shops sell. Weapons are limited to ones that fire normal bombs (no
  freeze, fly or heal bombs), so the bot aims the same way. The original gave every bot the same look.
- **Win rate** is shown in battles (it was always 0%).

### Items and upgrades

- **One click uses everything:** card upgrades in the album use all the copies, drilling a hole uses all the
  matching Mũi khoan, and Tu luyện uses the whole stack of potions in the slot (the daily limit and the stat
  cap still apply).
- **Holes 5 and 6 go to level 5** with Mũi khoan cấp 5 (the client stopped at level 4).
- **Selling:** valuable equipment (+7 and higher) can be sold. The game still asks for confirmation.

## Backup and moving the server

- `deploy/docker/backup.sh` writes one file with the game databases (procedures included) and `.env`, and with
  `--with-art` the game art. It stops the game server during the dump so online players are saved (`--online`
  skips that). `deploy/docker/restore.sh` puts such a backup on this or a new machine: `.env` from the backup when
  there is none, the art, and the databases replaced; MariaDB is started first if needed. See README,
  "Backup, and moving the server to another machine".

## Admin site

The original GameAdmin site (WebForms) runs again on .NET 8 (`GameAdmin.Web`), with these additions:

- **Cấu hình:** the game options above.
- **Thông báo:** add, edit and delete the server notices players see when they log in (the `Edictum_List`
  table), with start and end dates. Changes apply without a restart.
- **SendMail:** the last receiver is remembered; attached items default to permanent and fully composed.

## Bug fixes

### Game client (browser / Ruffle)

- **A character with star-upgrade stones could not reach the lobby:** the forge's list of those stones (Bùa Tăng
  Sao, Đá Tăng Sao Lv1-3: CategoryID 11, Property1 117/118, which battle drops give) was made after the items
  were sorted into it, so entering the lobby stopped with Error #1009 in `StoreModel.pickValidItemsOutOf`. It is
  now made first.
- **Dungeon stage stuck at 98-99% for a file VNG no longer has:** a mission asks the room to load extra art files
  (`AddLoadingFile`) and match loading waited until each file's class was there. Some are gone from the art
  upstream today (e.g. `image/game/effect/3/1124object3.swf`, `game.crazyTank.view.Focus`, Bộ Lạc Tà Thần stage
  3), so everyone stayed at 99% until the server gave up. A file that still fails after the client's retries now
  counts as loaded, and a map object whose art is missing is left empty instead of stopping the game with an error
  (`SimpleObject`, `TransmissionGate`). `deploy/check-mission-files.py` lists every mission, monster and map file the
  server cannot serve, and SWF files that load but do not have the class the game waits for.
- **A map whose fore or dead picture is missing no longer stops match loading:** the map loader counted those
  pictures only when they arrived, so one the art upstream no longer has (e.g. `image/map/1114/dead.png`) kept the
  match at 99%. The map view already copes without them (no foreground / no indestructible layer); the back
  picture is still required.
- **Two "Chọn phó bản" titles in a dungeon room:** before a dungeon is chosen, the room shows
  `image/map/10000/show1.jpg`, which in today's art already has a "Chọn phó bản" title, and the client drew its
  own "CHỌN PHÓ BẢN" button over it. The button now shows on mouse over only, as it already did over a chosen
  dungeon; clicking the picture still opens the dungeon list.
- **What a stuck match loading waits for:** when match loading has not finished after 50 seconds (the server
  gives up at 61), the client sends the list of what is still missing (bombs, map, players' outfits, pets)
  to the server's log: `Match loading timed out ... still waiting for: ...`. The game built this list but
  never showed it.
- **No more `circlelight/0.swf` errors:** a character with glowing armour but no weapon glow asked for a weapon
  glow file "0" that does not exist.
- **Freeze after every shot:** each crater a bomb dug stopped the game for about 150 ms (several per shot
  with 3-shot weapons). The hole was cut with `BitmapData.draw`, which Ruffle runs on the graphics card, and
  the next read of the ground (the crater rim, then the physics on every frame) waited for the whole map to
  be copied back. Craters are now dug with CPU copies only: about 1 ms each, with the same result.
- **Blurry text in fullscreen:** the game's text is drawn with the Liberation fonts (sharp at any size, with
  the Vietnamese letters) instead of being drawn into small bitmaps and stretched.
- **Music:** every room and map played the same track. Ruffle kept playing the previous track when the
  music stream was reused, so each track now gets its own stream.
- **Music volume:** the in-game music setting does nothing under Ruffle. The game page has its own
  volume slider (music and effects together), which the browser remembers.
- **Stutter before the battle rewards:** the reward screen took a snapshot of the map and used motion blur,
  both slow in Ruffle. The reward screen now shows over the live map, without the blur.
- **Cannot walk after being hit:** the map was broken where a shot landed, because of how Ruffle draws the
  crater edges. They are now masked with a method Ruffle renders correctly.
- **Drag and drop:** selling items and dragging them in the bag did nothing. Drop targets are now found
  with `hitTestPoint`, because Ruffle's `getObjectsUnderPoint` returns the wrong objects.
- **Vietnamese text:** characters with stacked diacritics were cut off ("Gà Sát Thủ" showed as "Gà Sát Th").
  Text in the game now uses the browser's fonts.
- **Blank texts:** alerts, tips, button labels and tooltips were empty because `language.txt` had lost its
  CRLF line endings. `.gitattributes` now keeps them.
- **Item tooltips** never appeared: the UI config was older than the game code. The missing piece is added
  by `deploy/patch-ui-config.py`.
- **Weapon tooltip** lost the strengthen bonus next to the damage ("60(+216)"); it shows again.
- **Loading time:** item and shop lists are parsed in time slices, instead of a fixed number per frame
  that added about 5 seconds to the loading screen.
- **Old client after an update:** browsers kept the client files from their cache; they now check for a new
  version on every load.
- **Disconnects** sent the player to `server_list.html`; they now go back to the login page.

### Game server

- **Missing map pictures in rooms:** some room screens ask for art at the site root (`/image/map/10000/samll_map.png`)
  instead of `/resource/image/...`, and got a 404. Tank.Web now serves `/image/...` as the art under `/resource/`.
- **Two requests that always failed (404) at start:** `Request/VoteSubmit.ashx` (is there a survey?) had no handler,
  and the weekly newspaper's `flash/weekly/weeklyinfo.xml` was never shipped. VoteSubmit now answers "no survey",
  and the newspaper is switched off in `config.xml` (`<WEEKLY enable="false"/>`; it had no pages anyway).
- **Bot stuck at 0% loading** now and then: the game server handled the fight server's packets on several
  threads, so the "start loading" packet could arrive at the bot before the bot knew its own game. The bot's
  reply was dropped. Packets are now handled in order.
- **Pet manh hóa:** with "use all", the stones needed for the next level were used, but only one stone's
  exp was added. Every stone now counts. Upgrading with no stones no longer throws an error.
- **Random login failures ("connection failed"):** about 1 login in 256 failed because the client
  sometimes sends its encrypted login data one byte short. The server now accepts it.
- **Road wouldn't start on Linux:** data files were opened as `datas/` while the folder is `Datas/`.
  This works on Windows but not on Linux, where file names are case-sensitive.
- **Battle stuck at 91% loading:** the pet skill "Hơi Thở Băng Giá" uses a ball with no explosion set, so
  the client waited forever for a file that does not exist. Fixed in the ball list and in
  `Database/mariadb/fixes.sql`.
- **Pet auto-attack never happened** for most pets: the skill's damage was 0 in the data (34 skills) or tuned
  for a hidden division by 3. Every auto-attack skill now deals the % its description says, set in
  `Database/mariadb/fixes.sql`. The skill has to be equipped in one of the pet's 3 skill slots.
- **Server notices:** the start date was ignored, and deleting the last notice never took effect until a
  restart.
- **Game AI scripts** were rebuilt from the original `Game.Server.dll`, because the scripts in git didn't
  match the shipped server.

### Database and hosting

- **Ải Viễn Chinh stuck at 98%, some characters' lobby not loading:** some SWF files the art upstream serves today
  start with a few extra bytes before the SWF (e.g. `image/game/living/living135.swf`: `00 03 5E 5F 5E`, then
  `CWS`). Today's client skips them; this 4.1 client cannot ("Error decompressing SWF: corrupt deflate stream"),
  so a mission with that monster never finished loading. Tank.Web removes those bytes when it downloads a SWF, and
  from files already in the cache when it starts. `deploy/check-resource-cache.py --fix` does the same by hand.
  That header (`00 03 5E 5F 5E`) is a marker the upstream puts on files it changed, of any type: it also flips
  every bit of byte 16 of the file. In `living135.swf` (Cảm tử quân in Pháo Đài Hắc Ám, Nô Lệ Mê Cung) that byte
  is in the compressed data, so it still did not unpack ("invalid code lengths set") and Pháo Đài Hắc Ám stage 1
  never loaded; the pictures of Thành Trời Ải 1/2 (`image/map/1616/back.jpg`, `1617/back.jpg`, `1617/dead.png`) and
  of craters 858/859 (Legend - Xích Chùy...) could not be read at all. Tank.Web (`ArtRepair`) now removes the
  marker and flips that byte back when it downloads a SWF, PNG, JPEG or GIF, and in the cache in the background at
  start. A SWF must then unpack completely (zlib checksum included; otherwise the one flipped byte is searched
  among the first 64 of its data) and a PNG header must match its CRC. `check-resource-cache.py --fix` does the
  same. A scan of every map, monster, mission and bomb file the database uses (3758) found 20 such files, all
  repaired this way.
  A player who reached such a mission before kept failing: the client saves every file it downloads in the
  browser's storage (once "save files" is allowed) before opening it, and loads it from there next time, broken
  bytes included. The client's file version (`<version ... to=...>` in `config.xml`) is now 18, which makes every
  client drop the files it saved (and its `?lv=` changes, so the browser's own cache is bypassed too).
- **Match loading stuck at 98% after downloading the art:** the art cache can hold the same folder in two
  spellings (`image/bomb/blastOut/` from the game's requests, `image/bomb/blastout/` from
  `prefetch-resources.py`), each with different files. The server looked in the first matching folder only, so
  the other folder's files could not be found and had to come from VNG again; when that failed, an item of the
  match never loaded. Every matching folder is now searched, and a file VNG has only in lower case is cached under
  that name, like the pre-download does.
- **Database moved to MariaDB:** SQL Server needs about 2 GB of RAM and has no ARM build. The
  procedures were translated to MariaDB (see [Database](README.md#database)).
- **Old code, newer database:** some stored procedures in the original database expected different
  parameters than this code sends. They were patched before the translation to MariaDB.
- **Linux and the browser:** every server runs on .NET 8 on Linux. Tank.Web serves the site, the client's
  HTTP API and the art files, and passes the game socket through a WebSocket, because Ruffle cannot open raw
  TCP sockets.
- **Vietnamese spelling:** about 150 kinds of typo fixed in the server messages, the client text, the login page and
  the game data (items, quests, pet skills, maps, events), e.g. "sử lý" → "xử lý", "thàng công" → "thành công",
  "hổ trợ" → "hỗ trợ", "tỉ xuất" → "tỉ suất". The database text is fixed in `Database/mariadb/Project_Game34.data.sql`,
  and the client XMLs in Tank.Request carry the same text.
