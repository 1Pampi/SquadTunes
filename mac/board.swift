// The sound board: clips are plain sound files of one channel, with an optional picture beside them. Same files as in the Linux version.
import AppKit
import AVFoundation
import SwiftUI
import UniformTypeIdentifiers

let RATE = 48000

struct Saved: Codable, Identifiable, Equatable { var id, name: String; var picture: Int; var seconds: Double }

@MainActor final class Board: ObservableObject {
    static let most = 60, longest = 60.0
    @Published private(set) var list: [Saved] = []
    private let folder: URL
    private var faces: [String: NSImage] = [:]

    init(_ folder: URL) {
        self.folder = folder
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let read = (try? Data(contentsOf: file("board", "json"))).flatMap { try? JSONDecoder().decode([Saved].self, from: $0) } ?? []
        list = read.filter { $0.id.range(of: "^[0-9a-f]{12}$", options: .regularExpression) != nil && FileManager.default.fileExists(atPath: sound($0.id).path) }
    }

    private func file(_ name: String, _ kind: String) -> URL { folder.appendingPathComponent(name + "." + kind) }
    private func save() { try? JSONEncoder().encode(list).write(to: file("board", "json"), options: .atomic) }
    func sound(_ id: String) -> URL { file(id, "wav") }
    func find(_ id: String) -> Saved? { list.first { $0.id == id } }

    /// Adds a clip, or changes the one with this id. No samples: only the name changes.
    func put(_ id: String, _ name: String, _ samples: [Float]) -> Saved? {
        let old = list.firstIndex { $0.id == id }
        if (!id.isEmpty && old == nil) || (old == nil && (samples.isEmpty || list.count >= Board.most)) { return nil }
        if !samples.isEmpty && (samples.count < RATE / 10 || Double(samples.count) > (Board.longest + 0.1) * Double(RATE)) { return nil }
        var new = old.map { list[$0] } ?? Saved(id: (0..<6).map { _ in String(format: "%02x", UInt8.random(in: 0...255)) }.joined(), name: "", picture: 0, seconds: 0)
        if !samples.isEmpty {
            do { try Board.wave(samples).write(to: sound(new.id), options: .atomic) } catch { return nil }
            new.seconds = Double(samples.count) / Double(RATE)
        }
        let short = String(name.split(whereSeparator: \.isWhitespace).joined(separator: " ").prefix(40))
        new.name = !short.isEmpty ? short : !new.name.isEmpty ? new.name : say("קטע \(list.count + 1)", "Clip \(list.count + 1)")
        if let o = old { list[o] = new } else { list.append(new) }
        save()
        return new
    }

    func setPicture(_ id: String, _ data: Data?) {
        guard let i = list.firstIndex(where: { $0.id == id }) else { return }
        if let d = data { guard (try? d.write(to: file(id, "jpg"), options: .atomic)) != nil else { return } }
        list[i].picture = data == nil ? 0 : max(list[i].picture + 1, Int(Date().timeIntervalSince1970))
        save()
    }

    func picture(_ id: String) -> Data? { (find(id)?.picture ?? 0) > 0 ? try? Data(contentsOf: file(id, "jpg")) : nil }

    func face(_ c: Saved) -> NSImage? {
        if c.picture == 0 { return nil }
        let key = "\(c.id).\(c.picture)"
        if faces[key] == nil { faces[key] = picture(c.id).flatMap(NSImage.init(data:)) }
        return faces[key]
    }

    func remove(_ id: String) {
        list.removeAll { $0.id == id }
        save()
        for kind in ["wav", "jpg"] { try? FileManager.default.removeItem(at: file(id, kind)) }
    }

    func move(_ id: String, _ by: Int) {
        guard let i = list.firstIndex(where: { $0.id == id }) else { return }
        let c = list.remove(at: i)
        list.insert(c, at: max(0, min(list.count, i + by)))
        save()
    }

    /// What I hear. Both sides, because one channel is not heard on a device with many.
    static func player(_ samples: [Float]) -> AVAudioPlayer? { try? AVAudioPlayer(data: wave(samples.flatMap { [$0, $0] }, 2)) }

    static func wave(_ samples: [Float], _ sides: Int = 1) -> Data {
        var d = Data()
        func number(_ v: Int, _ bytes: Int) { for b in 0..<bytes { d.append(UInt8(truncatingIfNeeded: v >> (8 * b))) } }
        d.append(contentsOf: Array("RIFF".utf8)); number(36 + samples.count * 2, 4); d.append(contentsOf: Array("WAVEfmt ".utf8))
        number(16, 4); number(1, 2); number(sides, 2); number(RATE, 4); number(RATE * 2 * sides, 4); number(2 * sides, 2); number(16, 2)
        d.append(contentsOf: Array("data".utf8)); number(samples.count * 2, 4)
        let whole = samples.map { Int16(max(-32767, min(32767, ($0 * 32767).rounded()))).littleEndian }
        whole.withUnsafeBytes { d.append(contentsOf: $0) }
        return d
    }
}

/// Reads any sound or video that the Mac can play.
enum Reader {
    enum Trouble: Error { case unread, long }

    static func samples(_ url: URL) async throws -> [Float] {
        let asset = AVURLAsset(url: url)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else { throw Trouble.unread }
        if try await asset.load(.duration).seconds > 1200 { throw Trouble.long }
        let reader = try AVAssetReader(asset: asset)
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: RATE, AVNumberOfChannelsKey: 1,
            AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false])
        reader.add(output)
        guard reader.startReading() else { throw Trouble.unread }
        var all: [Float] = []
        while let buffer = output.copyNextSampleBuffer() {
            guard let block = CMSampleBufferGetDataBuffer(buffer) else { continue }
            let count = CMBlockBufferGetDataLength(block) / 4
            var part = [Float](repeating: 0, count: count)
            CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: count * 4, destination: &part)
            all += part
        }
        if reader.status != .completed || all.count < RATE / 10 { throw Trouble.unread }
        return all
    }

    /// The length of the video, or nil for a file without a picture.
    static func movie(_ url: URL) async -> Double? {
        let asset = AVURLAsset(url: url)
        guard let t = try? await asset.loadTracks(withMediaType: .video), !t.isEmpty else { return nil }
        return try? await asset.load(.duration).seconds
    }

    static func frame(_ url: URL, _ second: Double) async -> CGImage? {
        let g = AVAssetImageGenerator(asset: AVURLAsset(url: url))
        g.appliesPreferredTrackTransform = true
        g.maximumSize = CGSize(width: 640, height: 640)
        g.requestedTimeToleranceBefore = CMTime(seconds: 0.1, preferredTimescale: 600)
        g.requestedTimeToleranceAfter = CMTime(seconds: 0.1, preferredTimescale: 600)
        return try? await g.image(at: CMTime(seconds: second, preferredTimescale: 600)).image
    }

    /// 320 by 180, from the middle.
    static func small(_ image: CGImage) -> Data? {
        guard let g = CGContext(data: nil, width: 320, height: 180, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        let k = max(320 / Double(image.width), 180 / Double(image.height)), w = Double(image.width) * k, h = Double(image.height) * k
        g.interpolationQuality = .high
        g.draw(image, in: CGRect(x: (320 - w) / 2, y: (180 - h) / 2, width: w, height: h))
        return g.makeImage().flatMap { NSBitmapImageRep(cgImage: $0).representation(using: .jpeg, properties: [.compressionFactor: 0.85]) }
    }
}

@MainActor final class Draft: ObservableObject, Identifiable {
    @Published var name: String
    @Published var note = say("קורא את הקובץ...", "Reading the file...")
    @Published var from = 0.0 { didSet { if from != oldValue { quiet() } } }
    @Published var to = 0.0 { didSet { if to != oldValue { quiet() } } }
    @Published private(set) var bars: [Float] = []
    @Published private(set) var picture: Data?
    @Published private(set) var film: Double? // the length of the video
    @Published var moment = 0.0 { didSet { if moment != oldValue { shoot() } } }
    @Published private(set) var playing = false
    let id: String
    private(set) var long = 0.0, pictureChanged = false
    private var samples: [Float] = [], player: AVAudioPlayer?, shot: Task<Void, Never>?, done: Timer?
    private let url: URL

    init(id: String, name: String, url: URL, picture: Data?) {
        self.id = id
        self.name = name
        self.url = url
        self.picture = picture
        Task {
            do {
                let s = try await Reader.samples(url)
                samples = s
                long = Double(s.count) / Double(RATE)
                let n = 300, step = max(1, s.count / n)
                let tops = (0..<n).map { i in stride(from: i * step, to: min(s.count, (i + 1) * step), by: max(1, step >> 8)).reduce(Float(0)) { max($0, abs(s[$1])) } }
                let top = max(0.001, tops.max() ?? 0)
                to = min(long, id.isEmpty ? Board.longest : long)
                bars = tops.map { $0 / top }
                note = ""
            } catch Reader.Trouble.long { note = say("הקובץ ארוך מדי. אפשר עד 20 דקות.", "The file is too long. Up to 20 minutes.") } catch {
                note = say("אי אפשר לקרוא את הקובץ הזה. נסה קובץ אחר, למשל MP4 או MP3.", "This file can't be read. Try another one, such as MP4 or MP3.")
            }
            if id.isEmpty { film = await Reader.movie(url) }
        }
    }

    func cut(start: Bool, _ t: Double) {
        let t = max(0, min(long, t))
        if start { from = min(t, long - 0.1); to = min(Board.longest + from, max(to, from + 0.1)) } else { to = max(t, 0.1); from = max(to - Board.longest, min(from, to - 0.1)) }
    }

    /// What friends get: the chosen part, at an even loudness, without a click at its ends.
    private func finished() -> [Float] {
        var s = Array(samples[max(0, Int(from * Double(RATE)))..<min(samples.count, Int(to * Double(RATE)))])
        let top = s.reduce(Float(0)) { max($0, abs($1)) }, level = (s.reduce(Float(0)) { $0 + $1 * $1 } / Float(max(1, s.count))).squareRoot()
        let gain = top > 0.001 ? min(0.18 / max(level, 1e-4), 0.95 / top, 8) : 1, fade = Float(max(1, min(480, s.count / 2)))
        for i in s.indices { s[i] *= gain * min(1, Float(i) / fade, Float(s.count - 1 - i) / fade) }
        return s
    }

    /// Nothing, when only the name or the picture changed.
    var result: [Float] { !id.isEmpty && from == 0 && abs(to - long) < 0.011 ? [] : finished() }

    func listen() {
        if playing { return quiet() }
        player = Board.player(finished())
        player?.play()
        playing = true
        done = Timer.scheduledTimer(withTimeInterval: (player?.duration ?? 0) + 0.1, repeats: false) { _ in MainActor.assumeIsolated { self.quiet() } }
    }

    func quiet() { done?.invalidate(); player?.stop(); player = nil; if playing { playing = false } }

    func setPicture(_ image: CGImage?) { picture = image.flatMap(Reader.small); pictureChanged = true }

    private func shoot() {
        shot?.cancel()
        shot = Task { if let f = await Reader.frame(url, moment), !Task.isCancelled { setPicture(f) } }
    }
}

struct Editor: View {
    @ObservedObject var draft: Draft
    @ObservedObject var model: Model
    @ObservedObject var keys: Shortcuts
    @State private var sure = false
    private var ready: Bool { !draft.bars.isEmpty }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(say("עריכת קטע", "Edit clip")).font(.headline)
            TextField(say("שם הקטע", "Clip name"), text: $draft.name).textFieldStyle(.roundedBorder).font(.system(size: 15))
            wave
            if ready {
                HStack {
                    Text(verbatim: String(format: "%.1f ", draft.to - draft.from) + say("שניות", "seconds")).foregroundStyle(Color.dim).monospacedDigit()
                    Spacer()
                    Button(draft.playing ? say("עצור", "Stop") : say("להשמיע לי", "Play it to me")) { draft.listen() }.buttonStyle(Key()).frame(width: 150)
                }
                edge(say("התחלה", "Start"), draft.from) { draft.cut(start: true, $0) }
                edge(say("סוף", "End"), draft.to) { draft.cut(start: false, $0) }
            }
            HStack(alignment: .top, spacing: 12) {
                Face(image: draft.picture.flatMap(NSImage.init(data:)), name: draft.name).frame(width: 160, height: 90).clipShape(.rect(cornerRadius: 12))
                VStack(spacing: 6) {
                    Button(say("תמונה מקובץ", "Picture from a file")) {
                        if let u = choose([.image]) { if let i = NSImage(contentsOf: u)?.cgImage(forProposedRect: nil, context: nil, hints: nil) { draft.setPicture(i) } }
                    }.buttonStyle(Key(height: 34))
                    if draft.picture != nil { Button(say("בלי תמונה", "No picture")) { draft.setPicture(nil) }.buttonStyle(Key(height: 34)) }
                }
            }
            if !draft.id.isEmpty { HStack { Text(say("מקש", "Key")); Spacer(); KeyButton(keys: keys, name: draft.id, title: say("מקש", "Key")).frame(width: 170) } }
            if !keys.note.isEmpty { Text(keys.note).foregroundStyle(Color.dim).font(.footnote).fixedSize(horizontal: false, vertical: true) }
            if let f = draft.film, f > 0 {
                Text(say("תמונה מתוך הסרטון: הזז לרגע שאתה רוצה", "Picture from the video: move to the moment you want")).foregroundStyle(Color.dim).font(.footnote)
                Slider(value: $draft.moment, in: 0...f).tint(.live).environment(\.layoutDirection, .leftToRight).accessibilityLabel(say("רגע בסרטון", "Moment in the video"))
            }
            if !draft.note.isEmpty { Text(draft.note).foregroundStyle(Color.dim) }
            HStack(spacing: 8) {
                Button(say("שמור", "Save")) { model.keep(draft) }.buttonStyle(Key(fill: .live, ink: .ink)).disabled(!ready)
                Button(say("ביטול", "Cancel")) { model.closeEditor() }.buttonStyle(Key())
            }
            if !draft.id.isEmpty {
                HStack(spacing: 8) {
                    Button(say("הזז אחורה", "Move back")) { model.board.move(draft.id, -1) }.buttonStyle(Key())
                    Button(say("הזז קדימה", "Move forward")) { model.board.move(draft.id, 1) }.buttonStyle(Key())
                    Button(sure ? say("ללחוץ שוב כדי למחוק", "Press again to delete") : say("מחק", "Delete")) {
                        if sure { model.stopClips(); model.board.remove(draft.id); keys.forget(draft.id); model.closeEditor() } else { sure = true }
                    }.buttonStyle(Key())
                }
            }
        }
        .padding(18).frame(width: 480).background(Color.panel).foregroundStyle(Color.bright)
        .environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight)
    }

    /// An ordinary picture and not a Canvas: that one needs a graphics card, and closes the app on a Mac without one.
    private var drawing: CGImage? {
        let bars = draft.bars, wide = 900, high = 180.0
        guard !bars.isEmpty, let g = CGContext(data: nil, width: wide, height: Int(high), bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        let step = Double(wide) / Double(bars.count), seen = NSAppearance(named: scheme == .dark ? .darkAqua : .aqua)!
        var live = CGColor.black, rest = CGColor.black
        seen.performAsCurrentDrawingAppearance { live = NSColor(Color.live).cgColor; rest = NSColor(Color.rest).cgColor }
        for (i, b) in bars.enumerated() {
            let second = Double(i) / Double(bars.count) * draft.long, h = max(4, Double(b) * high * 0.9)
            g.setFillColor(second >= draft.from && second <= draft.to ? live : rest)
            g.fill(CGRect(x: Double(i) * step, y: (high - h) / 2, width: max(1, step - 1), height: h))
        }
        return g.makeImage()
    }

    private var wave: some View {
        GeometryReader { box in
            ZStack { if let i = drawing { Image(decorative: i, scale: 2).resizable() } }.frame(width: box.size.width, height: box.size.height)
            .contentShape(.rect)
            .gesture(DragGesture(minimumDistance: 0).onChanged { d in
                guard ready else { return }
                let second = draft.long / Double(max(1, box.size.width))
                let first = Double(d.startLocation.x) * second, now = Double(d.location.x) * second
                if grip == nil { grip = abs(first - draft.from) < abs(first - draft.to) }
                draft.cut(start: grip!, now)
            }.onEnded { _ in grip = nil })
        }
        .frame(height: 90).background(Color.back, in: .rect(cornerRadius: 12)).environment(\.layoutDirection, .leftToRight).accessibilityHidden(true)
    }
    @State private var grip: Bool?
    @Environment(\.colorScheme) private var scheme

    private func edge(_ title: String, _ value: Double, _ set: @escaping (Double) -> Void) -> some View {
        HStack {
            Text(title).frame(width: 56, alignment: .leading)
            Slider(value: Binding(get: { value }, set: set), in: 0...max(0.1, draft.long)).tint(.live).environment(\.layoutDirection, .leftToRight).accessibilityLabel(title)
            Text(verbatim: String(format: "%.2f", value)).foregroundStyle(Color.dim).monospacedDigit().frame(width: 62)
        }
    }
}

@MainActor func choose(_ kinds: [UTType]) -> URL? {
    let p = NSOpenPanel()
    p.allowedContentTypes = kinds
    return p.runModal() == .OK ? p.url : nil
}

struct Face: View {
    let image: NSImage?, name: String
    var body: some View {
        Color(0x3a4e60).overlay {
            if let i = image { Image(nsImage: i).resizable().scaledToFill() } else { Text(verbatim: name.trimmingCharacters(in: .whitespaces).first.map { String($0).uppercased() } ?? "♪").font(.system(size: 26, weight: .bold)).foregroundStyle(Color.paper) }
        }.clipped()
    }
}

struct BoardCard: View {
    @ObservedObject var model: Model
    @ObservedObject var board: Board
    var across = 3, most = 290.0
    @State private var dropping = false

    var body: some View {
        Card {
            Text(say("לוח צלילים", "Sound board")).font(.headline)
            if board.list.isEmpty { Text(say("גרור לכאן שיר או סרטון, או שמור את 30 השניות האחרונות ששידרת.", "Drag a song or a video here, or keep the last 30 seconds that you shared.")).foregroundStyle(Color.dim) }
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: across), spacing: 8) { ForEach(board.list) { tile($0) } }
            }.frame(height: min(most, Double((board.list.count + across - 1) / across) * 104))
            HStack(spacing: 8) {
                Button(say("להוסיף קובץ", "Add a file")) { if let u = choose([.audio, .movie]) { model.edit(file: u) } }.buttonStyle(Key())
                Button(say("לשמור 30 שניות", "Keep 30 seconds")) { model.keepLast() }.buttonStyle(Key())
                Button(say("עצור הכול", "Stop all")) { model.stopClips() }.buttonStyle(Key()).disabled(model.playing.isEmpty)
            }
            if !model.boardNote.isEmpty { Text(model.boardNote).foregroundStyle(Color.dim).font(.footnote) }
            Choice(titles: [say("כולם", "Everyone"), say("רק החברים", "Friends only"), say("רק אני", "Only me")], chosen: $model.clipWho, height: 34)
            HStack { Text(say("עוצמת הקטעים", "Clip volume")); Spacer(); Text(verbatim: "\(Int((model.clipVolume * 100).rounded()))%").foregroundStyle(Color.dim).monospacedDigit() }
            Slider(value: $model.clipVolume, in: 0...1).tint(.live).accessibilityLabel(say("עוצמת הקטעים", "Clip volume"))
        }
        .dropDestination(for: URL.self) { urls, _ in if let u = urls.first(where: \.isFileURL) { model.edit(file: u) }; return !urls.isEmpty } isTargeted: { dropping = $0 }
        .overlay(RoundedRectangle(cornerRadius: 14).stroke(dropping ? Color.live : .clear, lineWidth: 2).allowsHitTesting(false))
    }

    private func tile(_ c: Saved) -> some View {
        let on = model.playing.contains(c.id)
        return ZStack(alignment: .topTrailing) {
            Button { model.play(c.id) } label: {
                VStack(spacing: 0) {
                    Face(image: board.face(c), name: c.name).frame(height: 66).overlay {
                        // Another press stops it. Nothing here moves while it plays, so a game loses nothing.
                        if on { Color.black.opacity(0.45).overlay { Image(systemName: "stop.fill").font(.system(size: 22)).foregroundStyle(Color.paper) } }
                    }
                    Text(verbatim: c.name).font(.system(size: 13)).lineLimit(1).padding(.horizontal, 6).frame(maxWidth: .infinity).frame(height: 28)
                }.background(Color.raised).clipShape(.rect(cornerRadius: 12)).overlay(RoundedRectangle(cornerRadius: 12).stroke(on ? Color.live : .clear, lineWidth: 2)).contentShape(.rect)
            }.buttonStyle(.plain).accessibilityLabel(c.name).accessibilityAddTraits(on ? .isSelected : [])
            Button { model.edit(saved: c) } label: { Image(systemName: "pencil").font(.system(size: 12)).frame(width: 26, height: 26).background(Color.back.opacity(0.8), in: .rect(cornerRadius: 8)) }
                .buttonStyle(.plain).padding(5).accessibilityLabel(say("עריכה של ", "Edit ") + c.name)
        }
    }
}
