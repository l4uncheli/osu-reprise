<p align="center">
  <img src="osu.Game.Rulesets.Reprise/Resources/reprise-icon.svg" width="96" alt="Reprise">
</p>

<h1 align="center">Reprise</h1>

<p align="center">
  a custom osu!lazer ruleset for practising beatmap sections.
</p>

<p align="center">
  <a href="https://github.com/l4uncheli/osu-reprise/releases/download/v0.1.0-alpha/reprise-v0.1.0-alpha.zip"><strong>download Reprise</strong></a> · <a href="#installation">install guide</a>
</p>

<p align="center">
  <img src="docs/images/reprise-setup.webp" width="500" alt="Reprise setup window demonstration">
</p>

## about

Reprise lets you practise specific parts of a beatmap without having to play through the entire map.

it uses the existing osu! gameplay mechanics, settings, skins and key bindings, with a dedicated practice (PR) mod built into a separate ruleset.

no modified client required.

## features

- section selection with zoomable waveforms and beat snapping
- beatmap overview with kiai and break indicators
- audio preview and scrubbing
- automatic section looping
- remembered sections for individual beatmap difficulties
- support for osu! skins, settings and compatible mods

## installation

1. download the Reprise `.zip` from the assets of a [release](https://github.com/l4uncheli/osu-reprise/releases) and extract it. inside, you'll find `osu.Game.Rulesets.Reprise.dll`.
2. open osu!lazer, go to settings and search for `open osu! folder`. click the button to open your data directory. if you'd rather skip the settings hunt, the default path on Windows is `%appdata%\osu`.
3. close osu!lazer.
4. open the `rulesets` folder (create it if it doesn't exist) and place `osu.Game.Rulesets.Reprise.dll` inside.
5. launch osu!lazer and select Reprise from the ruleset selector at the top of the screen.


<details>
<summary>can't find the ruleset selector?</summary>

<p align="left">
  <img src="docs/images/select-guide.png" width="600" alt="Reprise in the ruleset selector">
</p>

</details>


if your beatmaps are not visible, enable converted beatmaps in the song selection filters.

> this release was tested on osu!lazer [`2026.1215.0-lazer`](https://github.com/ppy/osu/releases/tag/2026.1215.0-lazer) on Windows. newer client versions may work, but compatibility isn't guaranteed.

## usage

select Reprise, choose a beatmap and your preferred compatible mods, then start playing with practice (PR) enabled. PR is enabled automatically when switching to Reprise, but you can disable it manually.

in the setup panel, select the section you want to practise, preview it if needed, and press play.

### controls

| input | action |
| --- | --- |
| drag overview markers | adjust the section boundaries |
| drag selected range in overview | move the entire section (while preview is off) |
| scrub in overview during preview | seek within the selected section |
| click or drag waveform | move through the beatmap |
| scroll | move by beat snap increments |
| shift + scroll | move four steps at a time |
| ctrl + scroll | change beat snap divisor |
| alt + scroll | zoom waveforms |
| click timestamp | enter an exact position |
| space | start or stop audio preview |

scroll shortcuts apply when hovering over a waveform. the space shortcut works while hovering over the setup panel, unless you're editing a timestamp.

enable `loop section` to repeat the selected section automatically.

enable `remember section` to restore the section the next time you play that difficulty.

## known limitations

> "i found a bug!!1! Reprise is broken!!"

maybe! it is an early alpha, after all. but some things are limitations of osu!lazer itself when dealing with custom rulesets:

- difficulty badges may display a question mark instead of the Reprise icon.
- replay playback and export are unavailable in the tested client, even for scores saved without PR.
- local scores created without PR may not be removable through the standard context menu (this and the replay playback issue are reported upstream in [ppy/osu#36596](https://github.com/ppy/osu/issues/36596)).

please don't open a Reprise issue just to report one of these known upstream limitations. if you run into an actual problem with Reprise, bug reports are VERY much welcome.

practice sessions with PR enabled do not save local scores or replays. this is intentional.

multiplayer is not supported.

## building from source

<details>
<summary>for developers (not required to install Reprise)</summary>

requires the .NET 10 SDK and the [osu! source tree](https://github.com/ppy/osu/tree/078f5a2263) at commit `078f5a2263`.

place the `osu.Game.Rulesets.Reprise` directory alongside the other ruleset projects in the osu! repository.

from the osu! repository root, run:

```sh
dotnet build osu.Game.Rulesets.Reprise/osu.Game.Rulesets.Reprise.csproj -c Release
```

the compiled DLL can be found in:

```text
osu.Game.Rulesets.Reprise/bin/Release/net10.0/
```

</details>

## feedback

bug reports and suggestions are welcome through [GitHub issues](https://github.com/l4uncheli/osu-reprise/issues).

## licence

MIT. see [LICENCE](LICENCE).

Reprise is an unofficial community project and is not affiliated with ppy.
