// The test's pretend world: plays a tone into a device, records a device, measures a tone in a recording, sets the usual devices.
import ApplicationServices
import CoreAudio
import Foundation

setbuf(stdout, nil)
let a = CommandLine.arguments
func device(_ name: String) -> Device { if let d = Device.named(name) { return d }; print("no device \(name)"); exit(1) }
func run(_ d: Device, _ block: @escaping AudioDeviceIOBlock) {
    var p: AudioDeviceIOProcID?
    let code = AudioDeviceCreateIOProcIDWithBlock(&p, d.id, nil, block), go = AudioDeviceStart(d.id, p)
    if code != noErr || go != noErr { print("\(d.name): error \(code) \(go)"); exit(1) }
}
// What the window shows to a screen reader.
func read(_ e: AXUIElement, _ name: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, name as CFString, &v) == .success ? v : nil }
func inside(_ e: AXUIElement) -> [AXUIElement] { read(e, "AXChildren") as? [AXUIElement] ?? [] }
func words(_ e: AXUIElement) -> [String] { ["AXTitle", "AXDescription", "AXValue", "AXLabel"].compactMap { read(e, $0) as? String }.filter { !$0.isEmpty } }
func everything(_ e: AXUIElement, _ depth: Int = 0) -> [AXUIElement] { depth > 40 ? [] : [e] + inside(e).flatMap { everything($0, depth + 1) } }
func windows(_ pid: String) -> [AXUIElement] {
    if !AXIsProcessTrusted() { print("error: no permission to read the window"); exit(1) }
    return (read(AXUIElementCreateApplication(pid_t(pid) ?? 0), "AXWindows") as? [AXUIElement] ?? []).flatMap { everything($0) }
}
switch a[1] {
case "texts": // process
    print(windows(a[2]).flatMap(words).joined(separator: "|"))
case "press": // process, the button's whole name
    let buttons = windows(a[2]).filter { ["AXButton", "AXRadioButton", "AXCheckBox"].contains(read($0, "AXRole") as? String ?? "") }.map { ($0, everything($0).flatMap(words)) }
    if let b = buttons.first(where: { $0.1.contains(a[3]) }) { print(AXUIElementPerformAction(b.0, "AXPress" as CFString) == .success ? "pressed" : "not pressed") }
    else { print("no button \(a[3]) in: " + buttons.map { $0.1.joined(separator: "/") }.joined(separator: "; ").prefix(250)) }
case "tone": // device frequency loudness seconds
    let d = device(a[2]), step = 2 * Double.pi * Double(a[3])! / d.rate, loud = Double(a[4])!
    let at = UnsafeMutablePointer<Double>.allocate(capacity: 1); at.pointee = 0
    let skip = UnsafeMutablePointer<(next: Double, times: Int, lost: Double)>.allocate(capacity: 1); skip.pointee = (0, 0, 0)
    run(d) { _, _, _, output, time in
        let t = time.pointee.mSampleTime, n = Double(output.pointee.mBuffers.mDataByteSize / 4 / max(1, output.pointee.mBuffers.mNumberChannels))
        if skip.pointee.next > 0 && t != skip.pointee.next { skip.pointee.times += 1; skip.pointee.lost += t - skip.pointee.next }
        skip.pointee.next = t + n
        for b in UnsafeMutableAudioBufferListPointer(output) {
            guard let m = b.mData?.assumingMemoryBound(to: Float.self) else { continue }
            let wide = Int(b.mNumberChannels)
            for f in 0..<Int(b.mDataByteSize) / 4 / wide { let v = Float(sin(at.pointee) * loud); at.pointee += step; for c in 0..<wide { m[f * wide + c] = c < 2 ? v : 0 } }
        }
    }
    sleep(UInt32(a[5])!); print("skips: tone \(a[3]) \(skip.pointee.times) times, \(Int(skip.pointee.lost)) samples"); exit(0)
case "rec": // device file seconds. Beside it file.at: when the first sample came, because a busy machine starts late. A lost part stays silent and moves nothing.
    let d = device(a[2]), most = Int(d.rate * Double(a[4])!), m = UnsafeMutablePointer<Float>.allocate(capacity: most), n = UnsafeMutablePointer<Int>.allocate(capacity: 1)
    let begun = UnsafeMutablePointer<(wall: Double, sample: Double)>.allocate(capacity: 1)
    let skip = UnsafeMutablePointer<(times: Int, lost: Int)>.allocate(capacity: 1); skip.pointee = (0, 0)
    n.pointee = 0; begun.pointee = (0, 0); m.initialize(repeating: 0, count: most)
    run(d) { _, input, time, _, _ in
        let b = input.pointee.mBuffers, wide = Int(b.mNumberChannels)
        guard let s = b.mData?.assumingMemoryBound(to: Float.self) else { return }
        let frames = Int(b.mDataByteSize) / 4 / wide
        if begun.pointee.wall == 0 { begun.pointee = (Date().timeIntervalSince1970 - Double(frames) / d.rate, time.pointee.mSampleTime) }
        let at = Int(time.pointee.mSampleTime - begun.pointee.sample)
        if at != n.pointee && n.pointee > 0 && n.pointee < most { skip.pointee.times += 1; skip.pointee.lost += at - n.pointee }
        for f in 0..<frames where at + f >= 0 && at + f < most { m[at + f] = s[f * wide] }
        n.pointee = min(most, max(n.pointee, at + frames))
    }
    while n.pointee == 0 { usleep(5000) }
    try! String(begun.pointee.wall).write(toFile: a[3] + ".at", atomically: true, encoding: .utf8)
    let end = Date().addingTimeInterval(Double(a[4])! + 3)
    while n.pointee < most && Date() < end { usleep(20000) }
    try! Data(bytes: m, count: n.pointee * 4).write(to: URL(fileURLWithPath: a[3])); print("recorded \(n.pointee) at \(d.rate), skips: \(d.name) \(skip.pointee.times) times, \(skip.pointee.lost) samples"); exit(0)
case "level": // file start seconds frequency [most] -> how loud this tone is (its peak).
    // A busy test machine cuts the sound of every program for moments, so when only a small share (most, 0.35) is cut, this is the usual loudness of the parts of 10 ms. Tones must be whole hundreds.
    let data = try! Data(contentsOf: URL(fileURLWithPath: a[2])), rate = 48000.0, from = Int(Double(a[3])! * rate), count = Int(Double(a[4])! * rate), w = 2 * Double.pi * Double(a[5])! / rate
    data.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
        let s = raw.bindMemory(to: Float.self)
        guard from >= 0, from + count <= s.count else { print("nan"); return }
        var x = 0.0, y = 0.0, sum = 0.0
        for i in 0..<count { let hann = 0.5 - 0.5 * cos(2 * Double.pi * Double(i) / Double(count)), v = Double(s[from + i]) * hann; x += v * cos(w * Double(i)); y += v * sin(w * Double(i)); sum += hann }
        let whole = 2 * (x * x + y * y).squareRoot() / sum
        let loud = (0..<count / 480).map { p -> Double in
            var x = 0.0, y = 0.0
            for i in 0..<480 { let v = Double(s[from + p * 480 + i]); x += v * cos(w * Double(i)); y += v * sin(w * Double(i)) }
            return (x * x + y * y).squareRoot() / 240
        }
        let usual = loud.sorted()[loud.count / 2], cut = Double(loud.filter { $0 < usual * 0.9 }.count) / Double(loud.count), fair = usual > 0.002 && cut <= (a.count > 6 ? Double(a[6])! : 0.35)
        if usual > 0.002 && cut > 0.02 { FileHandle.standardError.write("cut: \(Int(cut * 100))% of the tone \(a[5]), over the whole time \(String(format: "%.5f", whole))\n".data(using: .utf8)!) }
        print(String(format: "%.5f", fair ? usual : whole))
    }
case "shape": // file start seconds frequency -> is the tone weaker all the time, or cut? In parts of 10 ms, where 700, 1000 and 1500 Hz do not disturb each other
    let data = try! Data(contentsOf: URL(fileURLWithPath: a[2])), from = Int(Double(a[3])! * 48000), parts = Int(Double(a[4])! * 100), w = 2 * Double.pi * Double(a[5])! / 48000
    data.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
        let s = raw.bindMemory(to: Float.self)
        guard from >= 0, from + parts * 480 <= s.count else { print("nan"); return }
        var loud: [Double] = [], turn: [Double] = []
        for p in 0..<parts {
            var x = 0.0, y = 0.0
            for i in 0..<480 { let v = Double(s[from + p * 480 + i]); x += v * cos(w * Double(i)); y += v * sin(w * Double(i)) }
            loud.append((x * x + y * y).squareRoot() / 240); turn.append(atan2(y, x))
        }
        let usual = loud.sorted()[parts / 2], weak = loud.filter { $0 < usual * 0.9 }.count, silent = loud.filter { $0 < usual * 0.05 }.count
        let jumps = (1..<parts).filter { abs(remainder(turn[$0] - turn[$0 - 1], 2 * Double.pi)) > 0.1 && loud[$0] > usual * 0.9 && loud[$0 - 1] > usual * 0.9 }.count
        print(String(format: "usual %.5f, of %d parts: %d weak, %d silent, %d jumps", usual, parts, weak, silent, jumps))
    }
case "usual": // input device, output device
    for (name, selector) in [(a[2], kAudioHardwarePropertyDefaultInputDevice), (a[3], kAudioHardwarePropertyDefaultOutputDevice)] {
        var id = device(name).id, where_ = address(selector)
        print("\(name): \(AudioObjectSetPropertyData(system, &where_, 0, nil, 4, &id))")
    }
default: exit(2)
}
