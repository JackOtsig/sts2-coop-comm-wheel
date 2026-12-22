# Co-op Comm Wheel

A mod for Slay the Spire 2. [Get it on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3860763112).

The game's Ping button only ever says "hurry up". This mod turns it into a wheel of eight messages you can change, so you can tell your partner more than that without leaving the game.

## What you get

- The **Ping** button is always there in a co-op run: under End Turn in a fight, under the player list everywhere else. Click it, or hold **C**, and pick a message. On a controller, hold the right stick in and tilt it.
- Two wheels: one for fights ("Focus (target)!", "I need block!", "Wait, I'm planning", "Hurry up!"...) and one for the map, shops and events ("Let's go here", "Should I pick (target)?", "I need to rest"...). Only the one that fits shows. (target) becomes the name of what you point at.
- Messages show in the game's own speech bubble over your character in a fight, and in a small line next to your name elsewhere.
- Some messages point at something first. In a fight you aim at an enemy with the game's targeting arrow, and everyone sees your marker over it. Outside fights you click the card, relic, reward or map node you mean.
- Pings that fill in numbers, which you put on a slot in the settings: a damage check that asks everyone's game how much damage they can do this turn and gives the team total (against the enemy you pointed at, if you did), a danger check, your HP, block, energy, potions, gold and more.
- When you put Vulnerable, Doom or one of the co-op debuffs (Knockdown, Flanking, Tag Team) on an enemy, the others are told so they can follow up. Weak, Poison and a few others can be turned on in the settings. At most two a turn (the co-op debuffs always go through), and each one can be turned off or reworded.
- Hurry Up in a fight still sends the game's own ping, so players without the mod see it too.
- You can also type a short message: press **T** or click **Chat**, type up to 100 letters, and press Enter. While the chat is open, the last 30 messages show above the line you type in, and the game's hotkeys are off so a letter can't end your turn.
- The mod's own text is in English or Simplified Chinese, following the game's language setting (Traditional Chinese too).

## Settings

Everything is set in [SSMM (Slay the Spire Mod Menu)](https://steamcommunity.com/sharedfiles/filedetails/?id=3852639375). It's optional, but you need it to put the number pings on a wheel. Without it the mod uses the default wheels shown in the pictures.

- Each of the 16 slots: a plain message or one of the pings from a dropdown, its words (up to 60 letters, with blanks like {target} or {hp} that fill in), its icon, and whether you point at something first.
- Each debuff's auto message: on or off, and what it says. Poison, Debilitate, Strength Loss and some rarer ones are there too, off unless you turn them on.
- The key that opens the wheel, how long messages stay up, whether you see other players' auto messages, and a switch that brings back the game's own Ping button.
- The chat: on or off, its key, whether you see what the others type, and how many messages the list keeps (10 to 50).

## Good to know

- The damage and block numbers count the cards in your hand with the energy you have now. Draw, energy gain and random effects aren't followed through, so those read "about".
- "Up to" for incoming damage counts every enemy attack as if it were aimed at you.
- A player without the mod shows as "?" in a damage or danger check, and isn't counted in the team total.
- Messages are rate-limited, and other players' messages always show as plain text.
- The chat needs a keyboard; on a controller, use the wheel. You can't mute one player: "Show what the others type" hides everyone's typed lines.
- This version writes only the length of a typed message to the game's log, never the words. A partner still on 0.1.0 logs them in full.

**Co-op:** nobody has to have this mod to join, even if the host does. Messages go between players who have it, and the host has to be one of them. Players still on 0.1.0 see what others type like any other message. Nothing here changes the game, so it can't cause a desync.

![](docs/image.png)

![](docs/01-cw-fight-wheel.png)

![](docs/02-cw-fight-bubbles.png)

![](docs/03-cw-fight-check.png)

![](docs/04-cw-fight-auto.png)

![](docs/05-cw-map-wheel.png)

![](docs/06-cw-event-after.png)

![](docs/07-cw-ssmm.png)

## Building

You need the .NET 9 SDK. Run `dotnet build -c Release`. It uses your installed copy of the game if it finds one, and public reference assemblies if it doesn't. The mod is `bin/Release/net9.0/Sts2CommWheel.dll` plus `Sts2CommWheel.json`.

Built for game version 0.111.1. Some code comments mention `docs/`, `research/` and `tools/` files from my own workspace. They aren't in this repo and you don't need them to build.

## License

The code in this repo is under the [MIT license](LICENSE). This is an unofficial fan mod. Slay the Spire 2 belongs to Mega Crit, and none of the game's files are included.

## 简体中文

游戏自带的 Ping 按钮只能说“快点”。本模组把它变成一个可以自定义的八格交流轮盘。

联机时 Ping 按钮会一直显示：战斗中在“结束回合”下方，其他时候在玩家列表下方。点击它或按住 **C** 打开轮盘（手柄：按住右摇杆并拨动）。战斗和旅途各有一个轮盘，只显示合适的那个。消息会以游戏自带的对话气泡出现在角色上方，或显示在玩家名字旁边。

有些消息可以先指向目标：战斗中用游戏的瞄准箭头指向敌人，所有人都会看到你的标记；战斗外点击卡牌、遗物、奖励或地图节点。还可以在 SSMM 中把会自动填入数值的 Ping 放到轮盘上，例如询问全队本回合能打出多少伤害的“伤害统计”、“危险统计”、你的生命、格挡、能量、药水和金币等。你给敌人施加易伤、灾厄或击倒、夹击、多人组队时，会自动告知队友，每回合最多两条（击倒、夹击、多人组队不受此限）。虚弱、中毒等可以在设置中开启。

也可以打字：按 **T** 或点击“聊天”按钮，输入最多 100 个字，按回车发送，按 Esc 关闭。聊天打开时会显示最近 30 条消息，游戏快捷键暂时失效，打字不会误按结束回合。聊天需要键盘，使用手柄时请用轮盘。不能单独屏蔽某个玩家，只能在设置中隐藏所有人打的字。用中文输入法打字还没有实际测试过。还在用 0.1.0 的玩家会把你打的字当作普通消息显示。只在游戏日志中记录所打消息的长度，不记录内容（还在用 0.1.0 的玩家会记录完整内容）。

伤害和格挡数值按你当前的手牌和能量计算；抽牌、获得能量和随机效果不计入，这时会显示“约”。没有安装本模组的玩家在统计中显示为“?”，不计入全队总数。

设置在 SSMM（Slay the Spire Mod Menu）中，可以修改每个格子的消息、图标和 Ping 类型，以及每种减益的自动消息。SSMM 不是必需的，但要使用这些数值 Ping 需要它；没有它时本模组使用默认轮盘。

多人游戏中本模组是可选的：即使房主安装了，其他玩家没有安装也可以加入。消息只在安装了本模组的玩家之间传递，并且房主必须安装。本模组不改变游戏内容，不会导致不同步。

本模组的界面文字支持简体中文和繁體中文，跟随游戏的语言设置。
