// Friends hear a program next to your voice.
//
// macOS does not let a program add sound to an existing microphone, so the voice programs listen to a virtual one (BlackHole).
// One private aggregate device joins the real microphone, a tap on the chosen programs and the virtual microphone, and keeps their
// clocks together. It disappears with this process. The headphones and the system's settings are never changed.
import CoreAudio
import Foundation

/// A clip of the sound board on its way to friends. The sound thread moves it on; it is freed only after that thread let it go.
struct Clip {
    let data: UnsafeMutablePointer<Float>, count: Int, step: Double
    var at = 0.0, loud: Float, ending = false
}

/// Read by the sound thread, so it is plain memory: no locks and no Swift objects there.
struct Levels {
    var music: Float = 0.5, voice: Float = 1
    var width: Float = 1 // the tap makes the music weaker by the pairs of channels that its device has, so this returns it
    var musicNow: Float = 0, voiceNow: Float = 0
    var musicPeak: Float = 0, voicePeak: Float = 0
    let clips: UnsafeMutablePointer<UnsafeMutablePointer<Clip>?> // four places
    let last: UnsafeMutablePointer<Float>, lastSize: Int // the last 30 seconds of the music, round and round
    var lastAt = 0
}

@available(macOS 14.4, *)
final class Engine {
    let friends: Device
    var programs: [String]
    var onlyFriends: Bool
    let levels = UnsafeMutablePointer<Levels>.allocate(capacity: 1)
    private var tap = AudioObjectID(0), joined = AudioObjectID(0), runner: AudioDeviceIOProcID?
    private var tapped: [AudioObjectID] = [], muted = false, microphone = ""
    var running: Bool { joined != 0 }
    private var description = CATapDescription()

    init(friends: Device, programs: [String], onlyFriends: Bool, music: Float) {
        self.friends = friends
        self.programs = programs
        self.onlyFriends = onlyFriends
        let clips = UnsafeMutablePointer<UnsafeMutablePointer<Clip>?>.allocate(capacity: 4), size = Int(friends.rate) * 30
        clips.initialize(repeating: nil, count: 4)
        let last = UnsafeMutablePointer<Float>.allocate(capacity: max(1, size))
        last.initialize(repeating: 0, count: max(1, size))
        levels.initialize(to: Levels(music: music, clips: clips, last: last, lastSize: max(1, size)))
    }

    deinit { stop(); levels.pointee.clips.deallocate(); levels.pointee.last.deallocate(); levels.deallocate() }

    /// Friends hear it now. False: nobody listens, or four clips already play. samples: `RATE`, one channel.
    func play(_ samples: [Float], _ loud: Float) -> Int? {
        guard running, !samples.isEmpty, let place = (0..<4).first(where: { levels.pointee.clips[$0] == nil }) else { return nil }
        let data = UnsafeMutablePointer<Float>.allocate(capacity: samples.count), clip = UnsafeMutablePointer<Clip>.allocate(capacity: 1)
        data.initialize(from: samples, count: samples.count)
        clip.initialize(to: Clip(data: data, count: samples.count, step: 48000 / max(1, friends.rate), loud: loud))
        levels.pointee.clips[place] = clip
        return place
    }

    /// Fades it out, and frees it when the sound thread surely does not use it.
    func end(_ place: Int) {
        guard let clip = levels.pointee.clips[place] else { return }
        clip.pointee.ending = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { [self] in
            if levels.pointee.clips[place] == clip { levels.pointee.clips[place] = nil }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { clip.pointee.data.deallocate(); clip.deallocate() }
        }
    }

    /// The last 30 seconds that were shared, at `RATE`. Empty: nothing was heard.
    func lastSeconds() -> [Float] {
        let size = levels.pointee.lastSize, at = levels.pointee.lastAt, count = min(at, size)
        let s = (0..<count).map { levels.pointee.last[(at - count + $0) % size] }
        guard let first = s.firstIndex(where: { abs($0) > 0.001 }) else { return [] }
        let heard = Array(s[first...]), step = friends.rate / 48000
        if step == 1 { return heard }
        return (0..<Int(Double(heard.count) / step)).map { heard[min(heard.count - 1, Int(Double($0) * step))] }
    }

    private var wanted: [AudioObjectID] {
        Program.all.filter { p in programs.contains { $0.caseInsensitiveCompare(p.name) == .orderedSame } }.map(\.object).sorted()
    }

    /// Call when programs open or close, or the microphone is replaced. A program that joins does not interrupt the voice.
    func refresh() throws {
        guard let mic = Device.microphone, mic.id != friends.id else { stop(); throw Problem("Choose your real microphone in the system's sound settings") }
        let now = programs.isEmpty ? [] : wanted
        let playsOn = now.flatMap { objects($0, kAudioProcessPropertyDevices, kAudioObjectPropertyScopeOutput) }.map(Device.init)
        levels.pointee.width = max(1, Float((playsOn.isEmpty ? [Device.headphones].compactMap { $0 } : playsOn).map(\.width).max() ?? 2) / 2)
        if joined != 0 && mic.uid == microphone {
            if now == tapped && muted == onlyFriends { return }
            description.processes = now
            description.muteBehavior = onlyFriends ? .mutedWhenTapped : .unmuted
            var a = address(kAudioTapPropertyDescription), d = description
            let code = withUnsafeMutablePointer(to: &d) { AudioObjectSetPropertyData(tap, &a, 0, nil, UInt32(MemoryLayout<CATapDescription>.size), $0) }
            if code == noErr { (tapped, muted) = (now, onlyFriends); return }
            print("The tap was not changed in place (error \(code)), starting again")
        }
        stop()
        try start(mic, now)
    }

    private func start(_ mic: Device, _ processes: [AudioObjectID]) throws {
        description = CATapDescription(stereoMixdownOfProcesses: processes)
        description.uuid = UUID()
        description.name = "SquadTunes"
        description.isPrivate = true
        description.muteBehavior = onlyFriends ? .mutedWhenTapped : .unmuted
        try must(AudioHardwareCreateProcessTap(description, &tap), "The programs' sound can't be read")
        let parts: [String: Any] = [
            kAudioAggregateDeviceNameKey: "SquadTunes", kAudioAggregateDeviceUIDKey: "SquadTunes-" + UUID().uuidString,
            kAudioAggregateDeviceIsPrivateKey: true, kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceMainSubDeviceKey: friends.uid,
            kAudioAggregateDeviceTapAutoStartKey: false, // the voice does not wait for the music
            kAudioAggregateDeviceSubDeviceListKey: [[kAudioSubDeviceUIDKey: friends.uid], [kAudioSubDeviceUIDKey: mic.uid, kAudioSubDeviceDriftCompensationKey: true]],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapUIDKey: description.uuid.uuidString, kAudioSubTapDriftCompensationKey: true]],
        ]
        try must(AudioHardwareCreateAggregateDevice(parts as CFDictionary, &joined), "The devices can't be joined")
        // The sound comes in this order: what the virtual microphone itself hears, the real microphone, the programs.
        let first = friends.inputs, levels = self.levels
        try must(AudioDeviceCreateIOProcIDWithBlock(&runner, joined, nil) { _, input, _, output, _ in
            Engine.mix(UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input)), first, UnsafeMutableAudioBufferListPointer(output), levels)
        }, "The sound can't be read")
        try must(AudioDeviceStart(joined, runner), "The sound did not start")
        (tapped, muted) = (processes, onlyFriends)
        microphone = mic.uid
    }

    /// On the sound thread.
    private static func mix(_ input: UnsafeMutableAudioBufferListPointer, _ first: Int, _ output: UnsafeMutableAudioBufferListPointer, _ levels: UnsafeMutablePointer<Levels>) {
        for b in output { if let d = b.mData { memset(d, 0, Int(b.mDataByteSize)) } }
        guard output.count > 0, let out = output[0].mData?.assumingMemoryBound(to: Float.self), input.count > first + 1 else { return }
        let wide = Int(output[0].mNumberChannels), frames = Int(output[0].mDataByteSize) / 4 / max(1, wide)
        let mic = input[first], music = input[input.count - 1]
        let micWide = Int(mic.mNumberChannels), musicWide = Int(music.mNumberChannels)
        let voice = mic.mData?.assumingMemoryBound(to: Float.self), song = music.mData?.assumingMemoryBound(to: Float.self)
        let voiceFrames = Int(mic.mDataByteSize) / 4 / max(1, micWide), songFrames = Int(music.mDataByteSize) / 4 / max(1, musicWide)
        var musicTop: Float = 0, voiceTop: Float = 0
        let clips = levels.pointee.clips, places = (clips[0], clips[1], clips[2], clips[3])
        for f in 0..<frames {
            levels.pointee.musicNow += (levels.pointee.music * levels.pointee.width - levels.pointee.musicNow) * 0.001
            levels.pointee.voiceNow += (levels.pointee.voice - levels.pointee.voiceNow) * 0.001
            let v = voice != nil && f < voiceFrames ? voice![f * micWide] * levels.pointee.voiceNow : 0
            voiceTop = max(voiceTop, abs(v))
            let k = next(places.0) + next(places.1) + next(places.2) + next(places.3)
            if let s = song, f < songFrames {
                levels.pointee.last[levels.pointee.lastAt % levels.pointee.lastSize] = (s[f * musicWide] + s[f * musicWide + musicWide - 1]) / 2 * levels.pointee.width
                levels.pointee.lastAt += 1
            }
            for c in 0..<min(2, wide) {
                let m = song != nil && f < songFrames ? song![f * musicWide + min(c, musicWide - 1)] * levels.pointee.musicNow : 0
                musicTop = max(musicTop, abs(m))
                out[f * wide + c] = max(-0.98, min(0.98, v + m + k))
            }
        }
        levels.pointee.musicPeak = max(musicTop, levels.pointee.musicPeak * 0.95)
        levels.pointee.voicePeak = max(voiceTop, levels.pointee.voicePeak * 0.95)
    }

    @inline(__always) private static func next(_ clip: UnsafeMutablePointer<Clip>?) -> Float {
        guard let c = clip else { return 0 }
        let i = Int(c.pointee.at)
        if i + 1 >= c.pointee.count { return 0 }
        if c.pointee.ending { c.pointee.loud = max(0, c.pointee.loud - 0.001) }
        let part = Float(c.pointee.at - Double(i)), v = c.pointee.data[i] * (1 - part) + c.pointee.data[i + 1] * part
        c.pointee.at += c.pointee.step
        return v * c.pointee.loud
    }

    func stop() {
        if joined != 0 {
            if let r = runner { AudioDeviceStop(joined, r); AudioDeviceDestroyIOProcID(joined, r) }
            AudioHardwareDestroyAggregateDevice(joined)
        }
        if tap != 0 { AudioHardwareDestroyProcessTap(tap) }
        (joined, tap, runner, tapped, microphone) = (0, 0, nil, [], "")
        (levels.pointee.musicPeak, levels.pointee.voicePeak) = (0, 0)
    }
}
