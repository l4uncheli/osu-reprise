<p align="center">
  <img src="osu.Game.Rulesets.Reprise/Resources/reprise-icon.svg" width="96" alt="reprise">
</p>

<h1 align="center">reprise</h1>

<p align="center">
  a custom osu!lazer ruleset for practising beatmap sections.
</p>

## about

reprise lets you practise specific parts of a beatmap without having to play through the entire map.

it uses the existing osu! gameplay mechanics, settings, skins and key bindings, with a dedicated practice mod built into a separate ruleset.

no modified client required.

## features

- interactive section selection
- beatmap overview with kiai and break indicators
- zoomable audio waveforms
- adjustable beat snapping and precise timestamp input
- audio preview and scrubbing
- automatic section looping
- remembered sections for individual beatmap difficulties
- support for compatible osu! mods
- built-in no-fail behaviour
- no ranked scores or saved practice replays

## installation

1. download the reprise `.zip` from the assets of a [releases page](https://github.com/l4uncheli/osu-reprise/releases) and extract it. inside, you'll find `osu.Game.Rulesets.Reprise.dll`.
2. open osu!lazer, go to settings and search for `open osu! folder`. click the button to open your data directory. if you'd rather skip the settings hunt, the default path on Windows is `%appdata%\osu`.
3. close osu!lazer.
4. open the `rulesets` folder (create it if it doesn't exist) and place `osu.Game.Rulesets.Reprise.dll` inside.
5. launch osu!lazer and select reprise from the ruleset selector.

if your beatmaps are not visible, enable converted beatmaps in the song selection filters.

> this release was tested on osu!lazer [`2026.1117.0-lazer`](https://github.com/ppy/osu/releases/tag/2026.1117.0-lazer) on windows. newer client versions may work, but compatibility isn't guaranteed.

## usage

select reprise, choose a beatmap and your preferred mods, then start playing with practice (PR) enabled.

select the section you want to practise and press play.

### controls

| input | action |
| --- | --- |
| drag waveform | move through the beatmap |
| scroll | move by beat snap increments |
| shift + scroll | move faster |
| ctrl + scroll | change beat snap divisor |
| alt + scroll | zoom waveform |
| click timestamp | enter an exact position |
| space | start or stop audio preview |

scroll shortcuts apply when hovering over a waveform.

enable `loop section` to repeat the selected section automatically.

enable `remember section` to restore the section the next time you play that difficulty.

## known limitations

> "i found a bug!!1! reprise is broken!!"

maybe! it is an early alpha, after all. but some things are limitations of osu!lazer itself when dealing with custom rulesets:

- difficulty badges may display a question mark instead of the reprise icon.
- replay playback and export are unavailable.
- local scores created without PR may not be removable through the standard context menu.

the replay and score deletion issues have also been reported upstream in [ppy/osu#36596](https://github.com/ppy/osu/issues/36596).

please don't open a reprise issue just to report one of these known upstream limitations. if you run into an actual problem with reprise, bug reports are VERY much welcome.

practice sessions with PR enabled do not save local scores.

multiplayer is not supported.

## building from source

<details>
<summary>for developers (not required to install reprise)</summary>

requires the .NET 10 SDK and the [osu! source tree](https://github.com/ppy/osu/tree/078f5a2263) at commit `078f5a2263`.

place the `osu.Game.Rulesets.Reprise` directory alongside the other ruleset projects in the osu! repository.

from the osu! repository root, run:

```sh
dotnet build osu.Game.Rulesets.Reprise/osu.Game.Rulesets.Reprise.csproj -c Release
```

the compiled dll can be found in:

```text
osu.Game.Rulesets.Reprise/bin/Release/net10.0/
```

</details>

## feedback

bug reports and suggestions are welcome through [github issues](https://github.com/l4uncheli/osu-reprise/issues).

## licence

MIT. see [LICENCE](LICENCE).

reprise is an unofficial community project and is not affiliated with ppy.
