// Friends hear a program next to your voice.
//
// macOS does not let a program add sound to an existing microphone, so the voice programs listen to a virtual one (BlackHole).
// One private aggregate device joins the real microphone, a tap on the chosen programs and the virtual microphone, and keeps their
// clocks together. It disappears with this process. The headphones and the system's settings are never changed.
import CoreAudio
import Foundation

/// Read by the sound thread, so it is plain memory: no locks and no Swift objects there.
struct Levels {
    var music: Float = 0.5, voice: Float = 1
    var width: Float = 1 // the tap makes the music weaker by the pairs of channels that its device has, so this returns it
    var musicNow: Float = 0, voiceNow: Float = 0
    var musicPeak: Float = 0, voicePeak: Float = 0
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
        levels.initialize(to: Levels(music: music))
    }

    deinit { stop(); levels.deallocate() }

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
        for f in 0..<frames {
            levels.pointee.musicNow += (levels.pointee.music * levels.pointee.width - levels.pointee.musicNow) * 0.001
            levels.pointee.voiceNow += (levels.pointee.voice - levels.pointee.voiceNow) * 0.001
            let v = voice != nil && f < voiceFrames ? voice![f * micWide] * levels.pointee.voiceNow : 0
            voiceTop = max(voiceTop, abs(v))
            for c in 0..<min(2, wide) {
                let m = song != nil && f < songFrames ? song![f * musicWide + min(c, musicWide - 1)] * levels.pointee.musicNow : 0
                musicTop = max(musicTop, abs(m))
                out[f * wide + c] = max(-0.98, min(0.98, v + m))
            }
        }
        levels.pointee.musicPeak = max(musicTop, levels.pointee.musicPeak * 0.95)
        levels.pointee.voicePeak = max(voiceTop, levels.pointee.voicePeak * 0.95)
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
