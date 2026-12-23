# SquadTunes for Mac: a trial

Friends hear a program next to your voice, in Discord or in a game. Your headphones and microphone stay as they are.

There is a window with buttons, a volume for you and another for your friends, a sound board, and a phone remote. It has been tested only on test machines, with pretend sound devices, and not yet in a real call.

## Once

1. You need macOS 14.4 or newer.
2. Install [BlackHole 2ch](https://existential.audio/blackhole/), a free and open source virtual microphone. macOS can't add music to a regular microphone.
3. Build the app, with Apple's command line tools: `bash mac/build.sh`. It appears in `mac/build/SquadTunes.app`.
4. Open it, and allow the microphone and the recording of system audio.
5. In the sound settings of Discord or the game choose the microphone **BlackHole 2ch**.

## Good to know

- While SquadTunes is closed, that microphone is silent, **your voice included**. Open it again, or choose your usual microphone in Discord.
- The phone remote is off until you turn it on. It works only in your home network, and only with the secret code.
- The sound board plays what the Mac can open, such as MP3, M4A, WAV, MP4 and MOV.

## Without the window

```
mac/build/SquadTunes.app/Contents/MacOS/SquadTunes --list
mac/build/SquadTunes.app/Contents/MacOS/SquadTunes --volume 0.5 "Google Chrome"
```

`--only-friends` makes the program silent for you.

## Tests

`mac/tests/machine.sh` is only for temporary test machines: it changes the sound devices and the permissions.
