// Without arguments: the window. The command line: SquadTunes [--list] [--to DEVICE] [--volume 0.5] [--only-friends] PROGRAM...
import CoreAudio
import Foundation

setbuf(stdout, nil)
guard #available(macOS 14.4, *) else { print("SquadTunes needs macOS 14.4 or newer."); exit(1) }
if !CommandLine.arguments.dropFirst().contains(where: { $0.hasPrefix("--") }) { MainActor.assumeIsolated { runWindow() } }
var arguments = Array(CommandLine.arguments.dropFirst()), programs: [String] = [], to = "BlackHole 2ch", volume: Float = 0.5, only = false, list = false
while !arguments.isEmpty {
    let a = arguments.removeFirst()
    switch a {
    case "--list": list = true
    case "--only-friends": only = true
    case "--to" where !arguments.isEmpty: to = arguments.removeFirst()
    case "--volume" where !arguments.isEmpty: volume = min(1, max(0, Float(arguments.removeFirst()) ?? 0.5))
    default: programs.append(a)
    }
}
if list || programs.isEmpty {
    for d in Device.all { print("device: \(d.name)  in \(d.inputs) out \(d.outputs) rate \(Int(d.rate)) width \(d.width)") }
    for p in Program.all { print("program: \(p.name)\(p.plays ? "  plays" : "")\(p.listens ? "  listens" : "")") }
    exit(0)
}
guard let friends = Device.named(to) else { print("\(to) is not installed. See the instructions."); exit(1) }
let engine = Engine(friends: friends, programs: programs, onlyFriends: only, music: volume)
func look() { do { try engine.refresh() } catch { print("SquadTunes: \(error)") } }
let began = Date()
look()
print("started in \(Int(Date().timeIntervalSince(began) * 1000)) ms")
print("sharing \(programs.joined(separator: ", ")) in \(friends.name)")
var changes = [address(kAudioHardwarePropertyProcessObjectList), address(kAudioHardwarePropertyDefaultInputDevice), address(kAudioHardwarePropertyDefaultOutputDevice)]
for i in changes.indices { AudioObjectAddPropertyListenerBlock(system, &changes[i], .main) { _, _ in look() } }
var ends: [DispatchSourceSignal] = []
for s in [SIGINT, SIGTERM] {
    signal(s, SIG_IGN)
    let e = DispatchSource.makeSignalSource(signal: s, queue: .main)
    e.setEventHandler { engine.stop(); exit(0) }
    e.resume()
    ends.append(e)
}
let watch = DispatchSource.makeTimerSource(queue: .main)
var said = 0
watch.schedule(deadline: .now() + 1, repeating: 1)
watch.setEventHandler { let l = engine.levels.pointee; if l.skips != said { said = l.skips; print("skips: the app \(l.skips) times, \(Int(l.lost)) samples, after \(Int(Date().timeIntervalSince(began))) seconds") } }
watch.resume()
dispatchMain()
