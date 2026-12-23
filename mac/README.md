# SquadTunes for Mac: an experiment

Not an app yet: a command that proves the sound part. Friends hear a program next to your voice, and your headphones and microphone stay as they are.

Needs macOS 14.4 or newer, Apple's command line tools, and [BlackHole 2ch](https://github.com/ExistentialAudio/BlackHole), the virtual microphone.

```
bash mac/build.sh
mac/build/SquadTunes.app/Contents/MacOS/SquadTunes --list
mac/build/SquadTunes.app/Contents/MacOS/SquadTunes "Google Chrome" --volume 0.5
```

Choose **BlackHole 2ch** as the microphone in Discord or in the game. `--only-friends` makes the program silent for you.

While SquadTunes is closed, that microphone is silent, your voice included. Open it again, or choose your usual microphone.

`mac/tests/machine.sh` is only for temporary test machines: it changes the sound devices and the permissions.
