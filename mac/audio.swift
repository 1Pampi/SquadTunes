// Small helpers around Core Audio's properties.
import CoreAudio
import Foundation

struct Problem: Error, CustomStringConvertible {
    let description: String
    init(_ what: String, _ code: OSStatus = 0) { description = code == 0 ? what : "\(what) (error \(code))" }
}

func must(_ code: OSStatus, _ what: String) throws { if code != noErr { throw Problem(what, code) } }

func address(_ selector: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> AudioObjectPropertyAddress {
    AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
}

let system = AudioObjectID(kAudioObjectSystemObject)

func value<T>(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector, _ start: T) -> T? {
    var a = address(selector), size = UInt32(MemoryLayout<T>.size), v = start
    return withUnsafeMutablePointer(to: &v) { AudioObjectGetPropertyData(object, &a, 0, nil, &size, $0) } == noErr ? v : nil
}

func text(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector) -> String {
    var a = address(selector), size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size), v: Unmanaged<CFString>?
    let code = withUnsafeMutablePointer(to: &v) { AudioObjectGetPropertyData(object, &a, 0, nil, &size, $0) }
    return code == noErr ? (v?.takeRetainedValue() as String?) ?? "" : ""
}

func objects(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> [AudioObjectID] {
    var a = address(selector, scope), size = UInt32(0)
    guard AudioObjectGetPropertyDataSize(object, &a, 0, nil, &size) == noErr, size > 0 else { return [] }
    var list = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
    return AudioObjectGetPropertyData(object, &a, 0, nil, &size, &list) == noErr ? Array(list.prefix(Int(size) / MemoryLayout<AudioObjectID>.size)) : []
}

struct Device {
    let id: AudioObjectID
    var uid: String { text(id, kAudioDevicePropertyDeviceUID) }
    var name: String { text(id, kAudioObjectPropertyName) }
    var rate: Double { value(id, kAudioDevicePropertyNominalSampleRate, 0.0) ?? 0 }
    var inputs: Int { objects(id, kAudioDevicePropertyStreams, kAudioObjectPropertyScopeInput).count }
    var outputs: Int { objects(id, kAudioDevicePropertyStreams, kAudioObjectPropertyScopeOutput).count }

    /// How many channels it plays: 2 in headphones, more in some sound cards.
    var width: Int {
        objects(id, kAudioDevicePropertyStreams, kAudioObjectPropertyScopeOutput).reduce(0) { sum, stream in
            sum + Int(value(stream, kAudioStreamPropertyVirtualFormat, AudioStreamBasicDescription())?.mChannelsPerFrame ?? 0)
        }
    }

    static var all: [Device] { objects(system, kAudioHardwarePropertyDevices).map(Device.init) }
    static func named(_ name: String) -> Device? { all.first { $0.name == name || $0.uid == name } }
    static func usual(_ selector: AudioObjectPropertySelector) -> Device? { value(system, selector, AudioObjectID(0)).flatMap { $0 == 0 ? nil : Device(id: $0) } }
    static var headphones: Device? { usual(kAudioHardwarePropertyDefaultOutputDevice) }
    /// Not a virtual one: whoever made BlackHole the usual microphone still has a real one.
    static var microphone: Device? {
        if let c = UserDefaults.standard.string(forKey: "microphone"), !c.isEmpty, let d = all.first(where: { $0.uid == c && $0.inputs > 0 }) { return d }
        let usual = usual(kAudioHardwarePropertyDefaultInputDevice)
        if let u = usual, !u.name.hasPrefix("BlackHole 2ch") { return u }
        return all.first { $0.inputs > 0 && ![kAudioDeviceTransportTypeVirtual, kAudioDeviceTransportTypeAggregate].contains(value($0.id, kAudioDevicePropertyTransportType, UInt32(0)) ?? 0) }
    }
}

/// A program that uses sound. A browser plays through helpers, so all of them count as the app they live in.
struct Program {
    let object: AudioObjectID
    let name, path: String
    let plays, listens: Bool

    static var all: [Program] {
        objects(system, kAudioHardwarePropertyProcessObjectList).compactMap { o in
            guard let pid = value(o, kAudioProcessPropertyPID, pid_t(0)), pid > 0, pid != getpid(), let path = app(of: pid) else { return nil }
            let last = path.split(separator: "/").last.map(String.init) ?? path
            return Program(object: o, name: last.hasSuffix(".app") ? String(last.dropLast(4)) : last, path: path,
                           plays: value(o, kAudioProcessPropertyIsRunningOutput, UInt32(0)) == 1, listens: value(o, kAudioProcessPropertyIsRunningInput, UInt32(0)) == 1)
        }
    }

    func listens(to device: Device) -> Bool { listens && objects(object, kAudioProcessPropertyDevices, kAudioObjectPropertyScopeInput).contains(device.id) }

    private static func file(_ pid: pid_t) -> String? {
        var path = [CChar](repeating: 0, count: 4096)
        return proc_pidpath(pid, &path, 4096) > 0 ? String(cString: path) : nil
    }

    private static func bundle(_ path: String) -> String? { path.range(of: ".app/").map { String(path[..<$0.lowerBound]) + ".app" } }

    /// Safari plays through a part of the system that is not inside Safari. Only the system knows for whom it works.
    private static let owner: (@convention(c) (pid_t) -> pid_t)? = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "responsibility_get_pid_responsible_for_pid")
        .map { unsafeBitCast($0, to: (@convention(c) (pid_t) -> pid_t).self) }

    private static func app(of pid: pid_t) -> String? {
        guard let path = file(pid) else { return nil }
        if let b = bundle(path) { return b }
        if let o = owner?(pid), o > 0, o != pid, let b = file(o).flatMap(bundle) { return b }
        return path
    }
}
