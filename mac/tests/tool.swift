// The test's pretend world: plays a tone into a device, records a device, measures a tone in a recording, sets the usual devices.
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
switch a[1] {
case "tone": // device frequency loudness seconds
    let d = device(a[2]), step = 2 * Double.pi * Double(a[3])! / d.rate, loud = Double(a[4])!
    let at = UnsafeMutablePointer<Double>.allocate(capacity: 1); at.pointee = 0
    run(d) { _, _, _, output, _ in
        for b in UnsafeMutableAudioBufferListPointer(output) {
            guard let m = b.mData?.assumingMemoryBound(to: Float.self) else { continue }
            let wide = Int(b.mNumberChannels)
            for f in 0..<Int(b.mDataByteSize) / 4 / wide { let v = Float(sin(at.pointee) * loud); at.pointee += step; for c in 0..<wide { m[f * wide + c] = c < 2 ? v : 0 } }
        }
    }
    sleep(UInt32(a[5])!); exit(0)
case "rec": // device file seconds
    let d = device(a[2]), most = Int(d.rate * Double(a[4])!), m = UnsafeMutablePointer<Float>.allocate(capacity: most), n = UnsafeMutablePointer<Int>.allocate(capacity: 1)
    n.pointee = 0
    run(d) { _, input, _, _, _ in
        let b = input.pointee.mBuffers, wide = Int(b.mNumberChannels)
        guard let s = b.mData?.assumingMemoryBound(to: Float.self) else { return }
        for f in 0..<Int(b.mDataByteSize) / 4 / wide where n.pointee < most { m[n.pointee] = s[f * wide]; n.pointee += 1 }
    }
    let end = Date().addingTimeInterval(Double(a[4])! + 3)
    while n.pointee < most && Date() < end { usleep(20000) }
    try! Data(bytes: m, count: n.pointee * 4).write(to: URL(fileURLWithPath: a[3])); print("recorded \(n.pointee) at \(d.rate)"); exit(0)
case "level": // file start seconds frequency -> how loud this tone is (its peak)
    let data = try! Data(contentsOf: URL(fileURLWithPath: a[2])), rate = 48000.0, from = Int(Double(a[3])! * rate), count = Int(Double(a[4])! * rate), w = 2 * Double.pi * Double(a[5])! / rate
    data.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
        let s = raw.bindMemory(to: Float.self)
        guard from >= 0, from + count <= s.count else { print("nan"); return }
        var x = 0.0, y = 0.0, sum = 0.0
        for i in 0..<count { let hann = 0.5 - 0.5 * cos(2 * Double.pi * Double(i) / Double(count)), v = Double(s[from + i]) * hann; x += v * cos(w * Double(i)); y += v * sin(w * Double(i)); sum += hann }
        print(String(format: "%.5f", 2 * (x * x + y * y).squareRoot() / sum))
    }
case "usual": // input device, output device
    for (name, selector) in [(a[2], kAudioHardwarePropertyDefaultInputDevice), (a[3], kAudioHardwarePropertyDefaultOutputDevice)] {
        var id = device(name).id, where_ = address(selector)
        print("\(name): \(AudioObjectSetPropertyData(system, &where_, 0, nil, 4, &id))")
    }
default: exit(2)
}
