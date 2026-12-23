# Microphone component

Part of SquadTunes: `build.cmd` puts both files inside `SquadTunes.exe`.

`squadtunes_mic.dll` is a small Windows audio effect. Installed on the microphone you already use, it mixes the music
SquadTunes sends into your voice, before Windows gives the sound to Discord or a game. No virtual device is needed and
nothing has to be chosen in the game.

`squadtunes-mic.exe` installs, checks and removes it:

```
squadtunes-mic list
squadtunes-mic install --dry-run                  shows what would change, changes nothing
squadtunes-mic install --verify                  needs an administrator; undoes itself if Windows does not run the effect
squadtunes-mic uninstall --all --restart-audio
```

## What installing changes

- Copies the DLL to `%ProgramFiles%\SquadTunes` and registers it with Windows.
- Creates `%ProgramData%\SquadTunes`, with the shared file that carries the music and a small log.
- Adds the effect to the chosen microphone and turns "Audio enhancements" on for it.
- Unlinks the Windows effect pack (Voice Clarity) from this microphone. While it is linked, Windows loads no other effect.
- Restarts the Windows audio service, and services that depend on it, so all sound stops for a few seconds. The
  microphone is changed only while that service is stopped: the audio engine knows only the effects that were registered
  when it started, and a microphone that points to an unknown one cannot be opened (`0x887C003A`).

The old values are saved first, and removing puts them back. Values that something else changed meanwhile are left alone.

## Limits

- The DLL is not signed. With Smart App Control on, Windows blocks it.
- It runs in the Windows audio engine, not in games, but there is no promise that every anti-cheat accepts it.
- Any program on this computer that runs as you can also send sound through the shared file.
- Programs that open the microphone in exclusive mode do not get the music.

## Source

Based on [Somike 1.0.0](https://github.com/Eric-MR/somike) (commit `e4d8593`) by Eric-MR and the Somike contributors,
MIT License, see [LICENSE-somike.txt](LICENSE-somike.txt). Taken: the effect, the shared-file protocol and the installer.
Changed: own names and identity, no `--report`, `--verify`, and the effect pack. That Windows skips other effects while the
pack is linked was found by [zSound](https://github.com/heFRKN/zSound).
