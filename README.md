[![Combat Music — видео / video](https://img.youtube.com/vi/myGrkdZ3Doo/hqdefault.jpg)](https://youtu.be/myGrkdZ3Doo)

# Combat Music для CS:GO и CS2

Боевая музыка как в SWAT 4 и Ready or Not. Пока всё тихо — тишина, иногда еле слышный эмбиент. Началась перестрелка — врубается боевая музыка. Бой закончился — она плавно затихает.

## Что умеет

- Сама понимает, что начался бой: по твоим выстрелам, попаданиям по тебе, убийствам, флешкам и огню.
- Между боями изредка играет тихий эмбиент. Если во время него начался бой, сразу вступает боевой трек той же локации.
- Не мешает музыкальному набору игры.
- Живёт значком в трее, сама запускается и закрывается вместе с игрой.
- Работает на любом сервере, на сервере ничего настраивать не надо.

## Это безопасно?

Программа не лезет в игру и не читает её память. Данные ей присылает сама игра через Game State Integration — официальную функцию Valve, на которой работают подсветка клавиатур и турнирные оверлеи. Про противников игра ей ничего не сообщает, так что никакого преимущества она не даёт.

Исходники открыты (`src`, `watcher`), можно проверить каждую строчку и собрать самому.

## Установка

1. Скачай `CombatMusic.zip` из Releases.
2. Положи папку `combat_music` в папку игры:
   - CS:GO: рядом с `csgo.exe` и папкой `csgo`;
   - CS2: рядом с папкой `game`.
3. Запусти `install.bat`.
4. Закинь музыку в `music\combat` (боевая) и `music\ambient` (спокойная).
5. Запусти игру. Если она была открыта, перезапусти её один раз.

Удалить: запусти `uninstall.bat`, потом удали папку `combat_music`.

## Музыка

**Музыки в комплекте нет.** Рекомендуется добавить музыку из **SWAT 4** или **Ready or Not**, потому что у меня самого так стоит. А если бы я её добавил, меня бы уебали за авторские права, так что извиняйте, что ничего не добавил. Бери её из своей копии игры или из официального саундтрека. Подойдут и любые другие треки.

Называй треки по локациям, тогда эмбиент и боевая музыка будут связаны:

```
music\ambient\Red Library Offices (Ambient).mp3
music\combat\Red Library Offices (Combat 1).mp3
music\combat\Red Library Offices (Combat 2).mp3
```

Всё подробно (настройки, громкость, как называть треки) — в `readme.txt`.

## CS2

Должна работать, но в CS2 я её ещё не проверял потому что не тянет.

## Сборка из исходников

`build.bat` и `watcher\build_watcher.bat`. Нужен только .NET Framework 4, он уже есть в Windows 10 и 11.

Сделано вместе с Claude (Мой лучший друг).
Автор:x86

---

# Combat Music for CS:GO and CS2

Combat music like in SWAT 4 and Ready or Not. While things are quiet there is silence, now and then a barely audible ambient track. A firefight starts: combat music kicks in. The fight ends: it fades back out.

## What it does

- Figures out by itself that a fight has started: from your shots, hits on you, kills, flashes and fire.
- Now and then a quiet ambient track plays between fights. If a fight starts during it, the combat track of the same location takes over at once.
- Keeps out of the way of the game's music kit.
- Lives as a tray icon, starts and closes together with the game.
- Works on any server, nothing to set up server-side.

## Is it safe?

The program does not touch the game or read its memory. The game itself sends it data through Game State Integration, Valve's official feature that keyboard lighting and tournament overlays use. The game tells it nothing about enemies, so it gives no advantage.

The source is open (`src`, `watcher`): you can read every line and build it yourself.

## Installing

1. Download `CombatMusic.zip` from Releases.
2. Put the `combat_music` folder into the game folder:
   - CS:GO: next to `csgo.exe` and the `csgo` folder;
   - CS2: next to the `game` folder.
3. Run `install.bat`.
4. Put music into `music\combat` (fights) and `music\ambient` (calm).
5. Start the game. If it was already open, restart it once.

To remove: run `uninstall.bat`, then delete the `combat_music` folder.

## Music

**No music is included.** It's recommended to add music from **SWAT 4** or **Ready or Not**, because that's what I use myself. If I'd added it, I'd get fucked over for copyright, so sorry for not adding anything. Take it from your own copy of the game or from the official soundtrack. Any other tracks work too.

Name tracks by location so ambient and combat music are linked:

```
music\ambient\Red Library Offices (Ambient).mp3
music\combat\Red Library Offices (Combat 1).mp3
music\combat\Red Library Offices (Combat 2).mp3
```

Everything in detail (settings, volume, track naming) is in `readme.txt`.

## CS2

It should work, but I haven't tested it in CS2 yet because mine low end laptop cant run CS2.

## Building from source

`build.bat` and `watcher\build_watcher.bat`. Needs only .NET Framework 4, which is already in Windows 10 and 11.

Made together with Claude (My best friend).
Author:x86
