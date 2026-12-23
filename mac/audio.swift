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
    static var microphone: Device? { usual(kAudioHardwarePropertyDefaultInputDevice) }
}

/// A program that uses sound. A browser plays through helpers, so all of them count as the app they live in.
struct Program {
    let object: AudioObjectID
    let name: String
    let plays, listens: Bool

    static var all: [Program] {
        objects(system, kAudioHardwarePropertyProcessObjectList).compactMap { o in
            guard let pid = value(o, kAudioProcessPropertyPID, pid_t(0)), pid > 0, pid != getpid() else { return nil }
            var path = [CChar](repeating: 0, count: 4096)
            guard proc_pidpath(pid, &path, 4096) > 0 else { return nil }
            return Program(object: o, name: name(of: String(cString: path)), plays: value(o, kAudioProcessPropertyIsRunningOutput, UInt32(0)) == 1,
                           listens: value(o, kAudioProcessPropertyIsRunningInput, UInt32(0)) == 1)
        }
    }

    static func name(of path: String) -> String {
        let parts = path.split(separator: "/").map(String.init)
        if let app = parts.first(where: { $0.hasSuffix(".app") }) { return String(app.dropLast(4)) }
        return parts.last ?? path
    }
}
