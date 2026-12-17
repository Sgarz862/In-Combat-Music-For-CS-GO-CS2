COMBAT MUSIC ДЛЯ CS:GO
======================

Боевая музыка как в SWAT 4 и Ready or Not. Пока всё тихо — тишина, изредка
еле слышный эмбиент. Началась перестрелка: включается боевая музыка. Бой
закончился: она плавно затихает.

Окна у программы нет. Она живёт значком с нотой в трее возле часов
(в Windows 11 значок может прятаться под стрелкой ^). Запускается сама вместе
с игрой и закрывается вместе с ней (см. «Запуск вместе с игрой»).

В игру программа не встраивается и её память не читает. Игра сама
отправляет ей своё состояние через встроенный механизм Game State
Integration (файл csgo\cfg\gamestate_integration_combatmusic.cfg). Через
него же работают подсветка клавиатур и турнирные оверлеи. Поэтому музыка
работает на любом сервере, и на сервере ничего настраивать не нужно.


УСТАНОВКА
---------
1. Положи папку combat_music в папку игры:
     CS:GO:  ...\Counter-Strike Global Offensive\combat_music
             (рядом с csgo.exe и папкой csgo)
     CS2:    ...\Counter-Strike Global Offensive\combat_music
             (рядом с папкой game)
2. Запусти install.bat. Он запишет в игру файл
   gamestate_integration_combatmusic.cfg, добавит «сторожа» в автозагрузку
   Windows и сразу его запустит.
3. Положи свою музыку в music\combat и music\ambient (см. ниже). Музыки в
   комплекте нет: программа играет любые твои треки.
   Рекомендуется добавить музыку из SWAT 4 или Ready or Not, потому что у
   меня самого так стоит. А если бы я её добавил, меня бы уебали за
   авторские права, так что извиняйте, что ничего не добавил. Бери её из
   своей копии игры или из официального саундтрека.
4. Запусти игру (если она была открыта, перезапусти её один раз).
Удалить: uninstall.bat, потом удали папку combat_music.


КАК ПОЛЬЗОВАТЬСЯ
----------------
1. Боевые треки — в папку music\combat, эмбиент — в music\ambient (двойной
   щелчок по значку открывает папку с музыкой). Новые файлы подхватываются
   сами, перезапуск не нужен.
   Форматы: mp3 и wav (проверено), а также m4a, wma, flac; ogg обычно тоже.
2. Назови треки по локациям (см. «Как называть треки»), чтобы эмбиент и
   боевая музыка были связаны.
3. Играй. Больше ничего делать не нужно.


ЗАПУСК ВМЕСТЕ С ИГРОЙ
---------------------
Рядом с программой лежит маленький «сторож» CombatMusicWatcher.exe. Он
стартует вместе с Windows (ярлык «Combat Music Watcher (...)» в папке
автозагрузки: Win+R -> shell:startup; его добавляет install.bat), почти
не тратит ресурсы (~15 МБ памяти, процессор ~0) и раз в 2 секунды смотрит,
запущен ли csgo.exe из ЭТОЙ папки игры. Как только игра запустилась —
запускает CombatMusic.exe. Закрылась игра — программа закрывается сама (quit_with_game = true).
Если во время игры закрыть программу через «Exit», сторож не запустит её
снова до следующего запуска игры.
Если копий игры несколько (например, HoundStrike и CS:GO Legacy), у каждой
своя папка combat_music и свой сторож; каждый следит только за своей игрой.

Запустить программу вручную: CombatMusic.exe.
Пересобрать сторожа: watcher\build_watcher.bat.


CS:GO И CS2
-----------
Одна и та же программа работает и в CS:GO, и в CS2. Положи папку
combat_music в корень игры:
  CS:GO:  ...\Counter-Strike Global Offensive\combat_music
          (рядом с csgo.exe и папкой csgo)
  CS2:    ...\Counter-Strike Global Offensive\combat_music
          (рядом с папкой game)
Программа сама определит, какая перед ней игра, и положит файл
gamestate_integration_combatmusic.cfg куда нужно: в CS:GO это csgo\cfg,
в CS2 — game\csgo\cfg. Сторож ждёт и csgo.exe, и cs2.exe.
В CS2 программа пока не проверялась в игре.


ЦВЕТ ЗНАЧКА
-----------
  серый       игра не запущена
  оранжевый   игра запущена, но ещё не прислала данные
  синий       игра подключена, ждём боя
  красный     бой, играет музыка
  тёмный      звук выключен


МЕНЮ ЗНАЧКА (правая кнопка мыши)
--------------------------------
  Volume: N%                      общая громкость: поле для точного % и ползунок
  Mute                            без звука
  Test music                      боевая музыка без игры, чтобы послушать
  Ambient music                   включить / выключить эмбиент (галочка)
  Ambient volume: N%              громкость эмбиента (% от общей): поле
                                  для точного % и ползунок
  Test ambient music              послушать эмбиент
  Test ambient -> combat in 5 s   эмбиент, через 5 секунд боевой трек той же
                                  локации (проверка звука и связки треков)
  Next track                      следующий трек
  Open music folder               открыть папку с музыкой
  Settings (config.ini)           настройки
  Log                             журнал: что происходит, по шагам
  Start with Windows              запуск самой программы с Windows (обычно
                                  выключено: её запускает сторож)
  Restart (apply settings)        применить правки в config.ini
  Exit                            выход
Меню не закрывается после нажатия, можно поменять несколько вещей подряд.
Закрыть: щелчок мимо меню или Esc. Громкость меняется сразу, в config.ini
сохраняется, когда меню закрылось. Тест выключается повторным нажатием.


КОГДА НАЧИНАЕТСЯ БОЙ
--------------------
Программа знает только то, что игра сообщает о тебе самом:
  ты стреляешь (видно по патронам в магазине)    1 очко за выстрел
  по тебе попали                                 3 очка
  ты убил противника                             3 очка
  тебя ослепило флешкой или ты горишь            2 очка
Бой начинается, когда за 5 секунд набирается 3 очка: три выстрела, одно
попадание по тебе или одно убийство. Музыка нарастает за 1.5 - 2 секунды
(combat_fade_in). Если бой начался во время эмбиента — мгновенно, за
0.05 секунды, и тем же треком той же локации (см. ниже).

Если 6 секунд нет ни выстрелов, ни попаданий (quiet_after), музыка начинает
затихать и стихает полностью за 5 секунд (combat_fade_out). Выстрел или
попадание в это время снова поднимет её. Дотихла до конца: бой окончен.
Если тебя убили, раунд кончился или ты вышел из матча, музыка уходит быстрее,
за 2-3 секунды.

Боевые треки идут в случайном порядке, как перемешанная колода: ни один не
повторяется, пока не сыграют все, и одна локация не играет два раза подряд.
Если бой длится до конца трека, этот же трек зацикливается бесшовно (конец
плавно накладывается на начало, loop_crossfade). Новая локация берётся
только когда начинается новый бой. Отключить луп: loop_in_combat = false.

Промахи врага по тебе программа не видит: о противниках игра ей ничего не
сообщает. Значит, и преимущества в игре она не даёт.


ЭМБИЕНТ (МУЗЫКА СПОКОЙСТВИЯ)
----------------------------
Тихая атмосферная музыка между боями, треки в папке music\ambient.

Когда играет:
  - Редко: в начале раунда с шансом 20 % (ambient_chance = 0.2, примерно
    каждый пятый раунд) включается один трек, потом снова тишина.
  - Мало здоровья: когда HP падает ниже 30 (ambient_low_hp), эмбиент получает
    ещё один шанс в этом раунде — в 3 раза выше (ambient_low_hp_multiplier:
    0.2 x 3 = 60 %). Срабатывает, даже если в раунде уже был бой.
  - После боя в том же раунде эмбиент сам по себе не возвращается (кроме
    случая с малым HP).

Как звучит:
  - Тихо: громкость ambient_volume — процент от общей громкости. Меняется в
    меню значка («Ambient volume»).
  - Трек играет с начала и останавливается в случайном месте: не раньше 25
    секунд (ambient_length_min) и в любой момент вплоть до конца
    (ambient_length_max = 0). Примерно каждый четвёртый раз играет целиком
    (ambient_full_chance = 0.25).
  - В начале и в конце — плавный фейд, каждый раз случайный, 1.5-2 секунды
    (ambient_edge_fade_min / max).
  - Треки выбираются как боевые: перемешанная колода, без повторов, пока не
    сыграют все, одна локация не играет два раза подряд.
  - Где трек остановится, видно в журнале.

Чему не мешает:
  - Боевой музыке: новый эмбиент начинается только когда боевая музыка
    затихла полностью. Начался бой во время эмбиента — эмбиент уходит за 0.05
    секунды, и сразу вступает боевой трек ТОЙ ЖЕ локации.
  - Музыкальному набору игры (music kit): эмбиент молчит во время закупки,
    первые 20 секунд раунда (ambient_kit_start_gap), последние 12 секунд
    раунда и таймера бомбы (ambient_kit_end_gap), после конца раунда и после
    смерти. Время до конца раунда и до взрыва игра присылает сама (после
    одного перезапуска игры с новым cfg; в журнале появится «The game sends
    round timers»). Если не присылает — программа считает сама: бомба 40 с
    (ambient_bomb_timer), раунд 1:55 (ambient_round_time; на серверах с
    другой длиной раунда поменяй, 0 = не угадывать конец раунда).

Выключить эмбиент: снять галочку «Ambient music» в меню значка.


КАК НАЗЫВАТЬ ТРЕКИ (ЛОКАЦИИ И ПАРЫ)
-----------------------------------
Локация = часть имени файла до первой скобки «(». Если скобки нет, локация =
всё имя файла. Регистр букв не важен, что написано в скобках и после них —
тоже (Ambient, Ambient 2, Combat 3, « - SWAT 4» и т.п.).

Пара: эмбиент и боевой трек с одинаковым названием до скобки.
  music\ambient\Red Library Offices (Ambient) - SWAT 4.mp3
  music\combat\Red Library Offices (Combat 1) - SWAT 4.mp3
  music\combat\Red Library Offices (Combat 2) - SWAT 4.mp3

- После эмбиента включается СЛУЧАЙНЫЙ боевой трек этой локации. Номера не
  связаны: после (Ambient 1) может заиграть (Combat 3). Боевой трек, что был
  в прошлый раз, повторно не берётся, если есть другие.
- Пока хотя бы у одного эмбиента есть боевая пара, играют ТОЛЬКО эмбиенты с
  парой. Эмбиент без пары заиграет, только если пар нет вообще; если тогда
  начнётся бой, включится любой боевой трек.
- Один боевой трек может быть общим для нескольких локаций: напиши их
  подряд до скобки. «A-Bomb Nightclub  Old Granite Hotel (Combat 1).mp3» —
  пара и для «A-Bomb Nightclub (Ambient)», и для «Old Granite Hotel
  (Ambient 1)».
- Свои треки называй так же:
    My Song (Ambient).mp3   +   My Song (Combat 1).mp3
  Боевой трек без скобок (My Song.mp3) тоже считается локацией «My Song».


ПОЛЕЗНО ЗНАТЬ
-------------
- Музыка идёт мимо звуковых настроек игры: громкость меняется в меню
  значка или в микшере громкости Windows.
- Пока окно игры не активно (alt-tab), музыка молчит.
- Музыкальный набор CS:GO продолжает играть. Эмбиент под него
  подстраивается, а боевую музыку можно сделать слышнее, убавив музыку в
  настройках звука игры.
- На разминке музыки нет. Включить: play_in_warmup = true в config.ini.
- Все числа из этого файла меняются в config.ini (после правки — «Restart»
  в меню значка). Что значит каждый параметр — в файле settings instruction.txt. Старые названия настроек calm_... тоже понимаются, а старая
  папка music\calm сама переименуется в music\ambient.


ЕСЛИ НЕ РАБОТАЕТ
----------------
- В меню значка выбери «Test music» или «Test ambient music». Если
  заиграло, со звуком всё в порядке.
- Значок оранжевый и не синеет: перезапусти игру (cfg она читает только
  при старте) и проверь, что файл
  csgo\cfg\gamestate_integration_combatmusic.cfg на месте.
- Программа не запустилась вместе с игрой: проверь, что в диспетчере задач
  есть процесс CombatMusicWatcher.exe и ярлык «Combat Music Watcher» в
  автозагрузке (Win+R -> shell:startup).
- Подробности в журнале: меню значка, пункт «Log».
- Для отладки можно запустить CombatMusic.exe --console: появится окно с
  журналом и управлением с клавиатуры (T — тест, C — тест эмбиента,
  L — эмбиент -> бой через 5 с). Сначала закрой обычную копию через «Exit».


КАК УБРАТЬ
----------
1. Запусти uninstall.bat. Он закроет программу и сторожа из ЭТОЙ папки,
   уберёт сторожа из автозагрузки и удалит из игры
   gamestate_integration_combatmusic.cfg.
2. Удали папку combat_music.


ПЕРЕСБОРКА
----------
Исходники: src\CombatMusic.cs и src\Data.cs (программа), watcher\
CombatMusicWatcher.cs (сторож). Собрать заново: build.bat и
watcher\build_watcher.bat (сначала «Exit» в меню значка и завершить
сторожа, иначе exe заняты). Нужен только .NET Framework 4, он уже есть в
Windows 10 и 11.




================================================================================
                              ENGLISH VERSION
================================================================================

COMBAT MUSIC FOR CS:GO
======================

Combat music like in SWAT 4 and Ready or Not. While things are quiet there is
silence, now and then a barely audible ambient track. A firefight starts:
combat music comes in. The fight ends: it fades back out.

The program has no window. It lives as a music-note icon in the tray by the
clock (on Windows 11 the icon may hide under the ^ arrow). It starts by itself
together with the game and closes with it (see "Starting with the game").

The program does not embed into the game or read its memory. The game itself
sends it its state through the built-in Game State Integration feature (the file
csgo\cfg\gamestate_integration_combatmusic.cfg). The same feature powers
keyboard lighting and tournament overlays. That is why the music works on any
server, and nothing needs to be set up server-side.


INSTALLING
----------
1. Put the combat_music folder into the game folder:
     CS:GO:  ...\Counter-Strike Global Offensive\combat_music
             (next to csgo.exe and the csgo folder)
     CS2:    ...\Counter-Strike Global Offensive\combat_music
             (next to the game folder)
2. Run install.bat. It writes gamestate_integration_combatmusic.cfg into the
   game, adds the "watcher" to Windows startup and starts it right away.
3. Put your own music into music\combat and music\ambient (see below). No
   music is included: the program plays any tracks you give it.
   It's recommended to add music from SWAT 4 or Ready or Not, because that's
   what I use myself. If I'd added it, I'd get fucked over for copyright, so
   sorry for not adding anything. Take it from your own copy of the game or
   from the official soundtrack.
4. Start the game (if it was already open, restart it once).
To remove: run uninstall.bat, then delete the combat_music folder.


HOW TO USE
----------
1. Combat tracks go into music\combat, ambient tracks into music\ambient
   (double-clicking the icon opens the music folder). New files are picked up
   automatically, no restart needed.
   Formats: mp3 and wav (tested), plus m4a, wma, flac; ogg usually too.
2. Name the tracks by location (see "How to name tracks") so ambient and
   combat music are linked.
3. Just play. Nothing else to do.


STARTING WITH THE GAME
----------------------
Next to the program there is a tiny "watcher", CombatMusicWatcher.exe. It
starts with Windows (the "Combat Music Watcher (...)" shortcut in the Startup
folder: Win+R -> shell:startup; install.bat adds it), uses almost nothing
(~15 MB of memory, ~0 CPU) and every 2 seconds checks whether csgo.exe from
THIS game folder is running. As soon as the game starts, it launches
CombatMusic.exe. When the game closes, the program closes by itself
(quit_with_game = true).
If you close the program with "Exit" during a game, the watcher does not start
it again until the next game launch.
With several game installs (e.g. HoundStrike and CS:GO Legacy) each has its own
combat_music folder and its own watcher; each one watches only its own game.

Start the program by hand: CombatMusic.exe.
Rebuild the watcher: watcher\build_watcher.bat.


CS:GO AND CS2
-------------
The same program works in both CS:GO and CS2. Put the combat_music folder
into the game's root:
  CS:GO:  ...\Counter-Strike Global Offensive\combat_music
          (next to csgo.exe and the csgo folder)
  CS2:    ...\Counter-Strike Global Offensive\combat_music
          (next to the game folder)
The program finds out which game it is next to and puts the file
gamestate_integration_combatmusic.cfg where it belongs: csgo\cfg for CS:GO,
game\csgo\cfg for CS2. The watcher waits for both csgo.exe and cs2.exe.
The program has not been tested in CS2 yet.


ICON COLOR
----------
  gray      game not running
  orange    game running, but no data yet
  blue      game connected, waiting for a fight
  red       fight, music playing
  dark      sound muted


ICON MENU (right mouse button)
------------------------------
  Volume: N%                      main volume: a box for the exact % and a slider
  Mute                            no sound
  Test music                      combat music without the game, to listen
  Ambient music                   ambient on / off (check mark)
  Ambient volume: N%              ambient volume (% of main): a box for the
                                  exact % and a slider
  Test ambient music              listen to ambient music
  Test ambient -> combat in 5 s   ambient, then after 5 seconds a combat track
                                  of the same location (sound + track link)
  Next track                      next track
  Open music folder               open the music folder
  Settings (config.ini)           settings
  Log                             what happens, step by step
  Start with Windows              start the program itself with Windows
                                  (usually off: the watcher starts it)
  Restart (apply settings)        apply edits made in config.ini
  Exit                            exit
The menu stays open after a click, so you can change several things in a row.
Close it with a click outside or Esc. Volume applies at once and is saved to
config.ini when the menu closes. A test is turned off by clicking it again.


WHEN A FIGHT STARTS
-------------------
The program only knows what the game reports about you yourself:
  you shoot (seen from the magazine ammo)        1 point per shot
  you take a hit                                 3 points
  you kill an enemy                              3 points
  you get flashed or you are on fire             2 points
A fight starts when 3 points are gathered within 5 seconds: three shots, one
hit on you, or one kill. The music fades in over 2 seconds (combat_fade_in).
If the fight starts during ambient music, almost instantly, in 0.05 seconds, and
with a track of the same location (see below).

If there are no shots or hits for 6 seconds (quiet_after), the music starts to
fade and is gone in 5 seconds (combat_fade_out). A shot or a hit during that
time brings it back up. If it fades all the way out, the fight is over. If you
are killed, the round ends, or you leave the match, the music leaves faster, in
2-3 seconds.

Combat tracks play like a shuffled deck: none repeats until all have played,
and the same location never plays twice in a row. If a fight lasts to the end
of a track, that same track loops seamlessly (its end crossfades into its
start, loop_crossfade). A new location is only picked when a new fight starts.
Turn the loop off: loop_in_combat = false.

The program does not see the enemy's shots that miss you: the game tells it
nothing about opponents. So it gives no in-game advantage.


AMBIENT MUSIC
-------------
Quiet atmospheric music between fights, tracks in the music\ambient folder.

When it plays:
  - Rarely: at the start of a round, with a 20 % chance (ambient_chance = 0.2,
    about one round in five), one track plays, then silence again.
  - Low health: when your HP drops below 30 (ambient_low_hp), ambient gets one
    more chance this round, 3 times higher (ambient_low_hp_multiplier:
    0.2 x 3 = 60 %). This works even if the round already had a fight.
  - After a fight, ambient does not come back by itself in that round (except
    for the low-HP case).

How it sounds:
  - Quiet: ambient_volume is a percentage of the main volume. Change it in the
    icon menu ("Ambient volume").
  - A track plays from its start and stops at a random moment: not before 25
    seconds (ambient_length_min) and anywhere up to its very end
    (ambient_length_max = 0). About one time in four it plays all the way
    through (ambient_full_chance = 0.25).
  - A smooth fade at the start and at the end, random each time, 1.5-2 seconds
    (ambient_edge_fade_min / max).
  - Tracks are picked like combat tracks: a shuffled deck, no repeats until
    all have played, the same location never twice in a row.
  - Where a track will stop is shown in the log.

What it never gets in the way of:
  - Combat music: a new ambient track starts only after combat music has faded
    out completely. A fight starts during ambient: ambient leaves in 0.05
    seconds and a combat track of the SAME location kicks in at once.
  - The game's music kit: ambient keeps quiet during freezetime, for the first
    20 seconds of the round (ambient_kit_start_gap), in the last 12 seconds of
    the round and of the bomb timer (ambient_kit_end_gap), after the round ends
    and after you die. The game sends the time left in the round and to the
    explosion itself (after one game restart with the new cfg; the log then
    says "The game sends round timers"). If it does not, the program counts on
    its own: bomb 40 s (ambient_bomb_timer), round 1:55 (ambient_round_time;
    change it for servers with another round length, 0 = do not guess the
    round end).

Turn ambient off: uncheck "Ambient music" in the icon menu.


HOW TO NAME TRACKS (LOCATIONS AND PAIRS)
----------------------------------------
Location = the file name up to the first "(" bracket. No bracket = the whole
file name. Letter case does not matter, and neither does anything in or after
the brackets (Ambient, Ambient 2, Combat 3, " - SWAT 4" etc.).

A pair: an ambient and a combat track with the same name before the bracket.
  music\ambient\Red Library Offices (Ambient) - SWAT 4.mp3
  music\combat\Red Library Offices (Combat 1) - SWAT 4.mp3
  music\combat\Red Library Offices (Combat 2) - SWAT 4.mp3

- After an ambient track a RANDOM combat track of that location plays. The
  numbers are not linked: (Ambient 1) may lead into (Combat 3). The combat
  track used last time is not repeated if there are others.
- While at least one ambient track has a combat pair, ONLY paired ambient
  tracks play. An unpaired one plays only if there are no pairs at all; a
  fight then starts any combat track.
- One combat track can serve several locations: write them one after another
  before the bracket. "A-Bomb Nightclub  Old Granite Hotel (Combat 1).mp3"
  pairs with both "A-Bomb Nightclub (Ambient)" and "Old Granite Hotel
  (Ambient 1)".
- Name your own tracks the same way:
    My Song (Ambient).mp3   +   My Song (Combat 1).mp3
  A combat track without brackets (My Song.mp3) also counts as "My Song".


GOOD TO KNOW
------------
- The music bypasses the game's sound settings: change the volume in the icon
  menu or in the Windows volume mixer.
- While the game window is not active (alt-tab), the music is silent.
- CS:GO's music kit keeps playing. Ambient works around it; to make combat
  music stand out, turn the music down in the game's audio settings.
- There is no music during warmup. To enable: play_in_warmup = true in
  config.ini.
- Every number in this file can be changed in config.ini (then "Restart" in
  the icon menu). What each setting means is in settings instruction.txt. The old calm_... setting names still work, and an old
  music\calm folder is renamed to music\ambient by itself.


IF IT DOES NOT WORK
-------------------
- In the icon menu pick "Test music" or "Test ambient music". If it plays,
  sound is fine.
- The icon is orange and does not turn blue: restart the game (it reads the cfg
  only at startup) and check that the file
  csgo\cfg\gamestate_integration_combatmusic.cfg is in place.
- The program did not start with the game: check that CombatMusicWatcher.exe
  is in Task Manager and the "Combat Music Watcher" shortcut is in Startup
  (Win+R -> shell:startup).
- Details are in the log: icon menu, "Log".
- For debugging you can run CombatMusic.exe --console: a window appears with the
  log and keyboard controls (T - test, C - ambient test, L - ambient -> combat
  in 5 s). Close the normal copy via "Exit" first.


HOW TO REMOVE
-------------
1. Run uninstall.bat. It closes the program and the watcher from THIS folder,
   removes the watcher from Windows startup and deletes
   gamestate_integration_combatmusic.cfg from the game.
2. Delete the combat_music folder.


REBUILDING
----------
Sources: src\CombatMusic.cs and src\Data.cs (the program),
watcher\CombatMusicWatcher.cs (the watcher). Rebuild: build.bat and
watcher\build_watcher.bat ("Exit" in the icon menu and end the watcher first,
otherwise the exe files are locked). It needs only .NET Framework 4, which is
already present on Windows 10 and 11.
