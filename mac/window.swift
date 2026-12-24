// The window. The microphone is open only while a program listens to the virtual one, and from then the voice always passes.
import AppKit
import AVFoundation
import CoreAudio
import ServiceManagement
import SwiftUI

var hebrew = (UserDefaults.standard.string(forKey: "language") ?? Locale.preferredLanguages.first ?? "en").hasPrefix("he")
func say(_ he: String, _ en: String) -> String { hebrew ? he : en }

extension Color {
    init(_ hex: Int) { self.init(red: Double(hex >> 16) / 255, green: Double(hex >> 8 & 255) / 255, blue: Double(hex & 255) / 255) }
    /// One colour for each look of the Mac.
    private init(_ light: Int, _ dark: Int) { self.init(nsColor: .pair(light, dark)) }
    static let back = Color(0xf3f1ed, 0x121417), panel = Color(0xffffff, 0x1c1f23), edge = Color(0xdcd8d1, 0x282c31), raised = Color(0xe4e0d9, 0x32373d), bright = Color(0x1c1f23, 0xf1efea), dim = Color(0x595e62, 0xa0a5a8)
    static let live = Color(0xc43a18, 0xff6b4a), ink = Color(0xffffff, 0x1c0e0a), good = Color(0x0b7540, 0x4ede8c), rest = Color(0xb4aea4, 0x4a5057)
    static let paper = Color(0xf1efea) // on pictures, in both looks
}

extension NSColor {
    static func pair(_ light: Int, _ dark: Int) -> NSColor {
        NSColor(name: nil) { a in
            let c = a.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? dark : light
            return NSColor(srgbRed: Double(c >> 16) / 255, green: Double(c >> 8 & 255) / 255, blue: Double(c & 255) / 255, alpha: 1)
        }
    }
}

@MainActor final class Model: ObservableObject {
    struct Row: Equatable, Identifiable { let name, path: String; let plays, chosen: Bool; var id: String { name } }
    enum Need { case nothing, blackhole, microphone }

    @Published private(set) var need = Need.nothing
    @Published private(set) var rows: [Row] = []
    @Published private(set) var status = ""
    @Published private(set) var good = false
    @Published private(set) var quiet = false // the chosen program plays and nothing arrives: maybe there is no permission
    @Published var clipWho = UserDefaults.standard.integer(forKey: "clipWho") { didSet { UserDefaults.standard.set(clipWho, forKey: "clipWho") } } // 0 everyone, 1 friends, 2 me
    @Published var clipVolume = UserDefaults.standard.object(forKey: "clips") as? Double ?? 0.7 { didSet { UserDefaults.standard.set(clipVolume, forKey: "clips") } }
    @Published private(set) var playing: Set<String> = []
    @Published private(set) var boardNote = ""
    @Published var draft: Draft?
    @Published var phoneOpen = false
    @Published var helpOpen = false
    @Published var optionsOpen = false { didSet { if optionsOpen { microphones = Device.all.filter { $0.inputs > 0 && !$0.name.hasPrefix("BlackHole 2ch") && !$0.name.hasPrefix("SquadTunes") }.map { ($0.uid, $0.name) } } } }
    @Published private(set) var check = "" // what do friends hear: record, play, nobody
    private(set) var microphones: [(uid: String, name: String)] = []
    @Published var microphone = UserDefaults.standard.string(forKey: "microphone") ?? "" { didSet { UserDefaults.standard.set(microphone, forKey: "microphone"); look() } }
    @Published var duck = Model.flag("duck", true) { didSet { UserDefaults.standard.set(duck, forKey: "duck"); engine?.levels.pointee.duck = duck } }
    @Published var cue = Model.flag("cue", true) { didSet { UserDefaults.standard.set(cue, forKey: "cue") } }
    @Published var autoLive = Model.flag("autoLive", false) { didSet { UserDefaults.standard.set(autoLive, forKey: "autoLive") } }
    @Published var theme = UserDefaults.standard.integer(forKey: "theme") { didSet { UserDefaults.standard.set(theme, forKey: "theme"); dress() } } // 0 like the Mac, 1 dark, 2 light
    @Published var startup = SMAppService.mainApp.status == .enabled { didSet { if startup != oldValue { openWithTheMac() } } }
    @Published private(set) var startupProblem = ""
    let keys = Shortcuts(), updater = Updater()
    var changed: () -> Void = {}, retitle: () -> Void = {}
    private var checkPlayer: AVAudioPlayer?, checkTimer: Timer?, beep: AVAudioPlayer?
    private static func flag(_ name: String, _ usual: Bool) -> Bool { UserDefaults.standard.object(forKey: name) == nil ? usual : UserDefaults.standard.bool(forKey: name) }
    @Published var remoteOn = UserDefaults.standard.bool(forKey: "remote") { didSet { UserDefaults.standard.set(remoteOn, forKey: "remote"); keepRemote() } }
    @Published private(set) var remoteLink: String?
    @Published private(set) var remoteProblem = ""
    let board = Board(FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("SquadTunes/board"))
    private struct Sound { let place: Int?, player: AVAudioPlayer?, until: Date }
    private var sounds: [String: Sound] = [:], remote: Remote?, phoneStatus = "off", ticks = 0
    @Published var sharing = false { didSet { look(); changed() } }
    @Published var onlyFriends = UserDefaults.standard.bool(forKey: "onlyFriends") { didSet { UserDefaults.standard.set(onlyFriends, forKey: "onlyFriends"); look(); changed() } }
    @Published var volume = UserDefaults.standard.object(forKey: "volume") as? Double ?? 0.5 { didSet { UserDefaults.standard.set(volume, forKey: "volume"); engine?.levels.pointee.music = Float(volume) } }
    @Published var mine = UserDefaults.standard.object(forKey: "mine") as? Double ?? 1 { didSet { UserDefaults.standard.set(mine, forKey: "mine"); keepMine() } }
    private let own = Own()
    private(set) var listeners: [String] = []
    private var chosen = UserDefaults.standard.stringArray(forKey: "programs") ?? []
    private var engine: Engine?, timer: Timer?, silence = 0, looking = false, watched = AudioObjectID(0)

    func dress() { NSApp.appearance = theme == 0 ? nil : NSAppearance(named: theme == 1 ? .darkAqua : .aqua) }

    func begin() {
        for s in [kAudioHardwarePropertyProcessObjectList, kAudioHardwarePropertyDefaultInputDevice, kAudioHardwarePropertyDefaultOutputDevice, kAudioHardwarePropertyDevices] { watch(system, s) }
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined { AVCaptureDevice.requestAccess(for: .audio) { _ in Task { @MainActor in self.look() } } }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { _ in MainActor.assumeIsolated { self.tick() } }
        timer?.tolerance = 0.3
        if remoteOn { keepRemote() }
        updater.inCall = { [weak self] in self?.listeners.isEmpty == false }
        updater.sharing = { [weak self] in self?.sharing == true }
        keys.begin { [weak self] in self?.shortcut($0) }
        // After an update the sharing goes on.
        let again = UserDefaults.standard.bool(forKey: "again")
        UserDefaults.standard.removeObject(forKey: "again")
        if (again || autoLive) && !chosen.isEmpty { sharing = true } else { look() }
    }

    /// From anywhere, also while a game is in front.
    private func shortcut(_ name: String) {
        switch name {
        case "toggle": if sharing || !chosen.isEmpty { sharing.toggle() }; sing(sharing)
        case "who": onlyFriends.toggle(); sing(!onlyFriends)
        case "louder": volume = min(1, volume + 0.05)
        case "quieter": volume = max(0, volume - 0.05)
        case "keep": sing(saveLast() != nil)
        case "stop": stopClips()
        default: if board.find(name) != nil { play(name) }
        }
    }

    /// A small sound for the user only: up for on, down for off.
    private func sing(_ up: Bool) {
        guard cue else { return }
        var s: [Float] = []
        for f in up ? [660.0, 880.0] : [880.0, 660.0] {
            for i in 0..<3360 {
                let t = Double(i), wave = sin(2 * Double.pi * f * t / Double(RATE)), edge = min(1.0, t / 240, (3360 - t) / 480)
                s.append(Float(0.08 * wave * edge))
            }
        }
        beep = Board.player(s)
        beep?.play()
    }

    /// Records five seconds of what friends hear and plays them to the user. A second press stops.
    func hear() {
        checkTimer?.invalidate()
        checkPlayer?.stop()
        checkPlayer = nil
        if check == "record" || check == "play" { check = ""; return }
        guard let e = engine, e.running, !listeners.isEmpty else { check = "nobody"; later(4) { self.check = "" }; return }
        e.listen()
        check = "record"
        later(5.2) {
            let s = self.engine?.heard() ?? []
            guard !s.isEmpty, let p = Board.player(s) else { self.check = ""; return }
            self.checkPlayer = p
            self.check = "play"
            p.play()
            self.later(p.duration + 0.2) { self.check = ""; self.checkPlayer = nil }
        }
    }

    private func later(_ seconds: Double, _ work: @escaping @MainActor () -> Void) {
        checkTimer = Timer.scheduledTimer(withTimeInterval: seconds, repeats: false) { _ in MainActor.assumeIsolated { work() } }
    }

    private func openWithTheMac() {
        startupProblem = ""
        do { if startup { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch {
            startupProblem = say("המק לא אישר. גרור את SquadTunes לתיקיית היישומים, או הוסף אותה בהגדרות המערכת, כללי, פריטי התחברות.", "macOS did not allow it. Drag SquadTunes to Applications, or add it in System Settings, General, Login Items.")
            if startup { startup = false }
        }
    }

    func speak(hebrew yes: Bool) {
        hebrew = yes
        UserDefaults.standard.set(yes ? "he" : "en", forKey: "language")
        objectWillChange.send()
        look()
        retitle()
    }

    private func watch(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector) {
        var a = address(selector)
        AudioObjectAddPropertyListenerBlock(object, &a, .main) { _, _ in MainActor.assumeIsolated { self.look() } }
    }

    func choose(_ name: String) {
        if chosen.contains(name) { chosen.removeAll { $0 == name } } else { chosen.append(name) }
        UserDefaults.standard.set(chosen, forKey: "programs")
        look()
    }

    func end() { timer?.invalidate(); stopClips(); remote?.stop(); own.stop(); engine?.stop() }

    // The sound board.

    /// A second press stops the clip.
    func play(_ id: String) {
        if sounds[id] != nil { return finish(id) }
        guard let c = board.find(id), let data = try? Data(contentsOf: board.sound(id)), data.count > 44 else { return }
        var place: Int?, player: AVAudioPlayer?
        let samples = data.dropFirst(44).withUnsafeBytes { raw in (0..<raw.count / 2).map { Float(Int16(littleEndian: raw.loadUnaligned(fromByteOffset: $0 * 2, as: Int16.self))) / 32768 } }
        if clipWho != 2, let e = engine { place = e.play(samples, Float(clipVolume)) }
        if clipWho != 1 {
            player = Board.player(samples)
            player?.volume = Float(clipVolume)
            player?.play()
        }
        if place == nil && player == nil { boardNote = say("עוד אין מי שישמע. היכנס לשיחה בדיסקורד או במשחק.", "Nobody can hear it yet. Join a call in Discord or a game."); return }
        if !boardNote.isEmpty { boardNote = "" }
        sounds[id] = Sound(place: place, player: player, until: Date().addingTimeInterval(c.seconds + 0.2))
        playing.insert(id)
        DispatchQueue.main.asyncAfter(deadline: .now() + c.seconds + 0.3) { MainActor.assumeIsolated { if let s = self.sounds[id], s.until < Date() { self.finish(id) } } }
    }

    private func finish(_ id: String) {
        guard let s = sounds.removeValue(forKey: id) else { return }
        if let p = s.place { engine?.end(p) }
        s.player?.stop()
        playing.remove(id)
    }

    func stopClips() { for id in Array(sounds.keys) { finish(id) } }

    func edit(file: URL) { draft = Draft(id: "", name: String(file.deletingPathExtension().lastPathComponent.prefix(40)), url: file, picture: nil) }
    func edit(saved: Saved) { draft = Draft(id: saved.id, name: saved.name, url: board.sound(saved.id), picture: board.picture(saved.id)) }
    func closeEditor() { if keys.recording != nil { keys.finish() }; draft?.quiet(); draft = nil }

    func keep(_ d: Draft) {
        stopClips()
        guard let c = board.put(d.id, d.name, d.result) else { d.note = say("השמירה לא הצליחה. ייתכן שהלוח מלא (60 קטעים).", "It was not saved. The board may be full (60 clips)."); return }
        if d.pictureChanged { board.setPicture(c.id, d.picture) }
        closeEditor()
    }

    @discardableResult private func saveLast() -> Saved? {
        let s = engine?.lastSeconds() ?? []
        return s.isEmpty ? nil : board.put("", "", s)
    }

    func keepLast() {
        guard let c = saveLast() else { boardNote = say("עוד לא שידרת כלום לשמור.", "You have not shared anything yet."); return }
        boardNote = ""
        edit(saved: c)
    }

    // The phone.

    /// Starts, stops or moves the phone's server.
    private func keepRemote() {
        let address = remoteOn ? Remote.home() : nil, saved = UserDefaults.standard.string(forKey: "remoteKey") ?? ""
        let key = saved.count == 32 ? saved : (0..<16).map { _ in String(format: "%02x", UInt8.random(in: 0...255)) }.joined()
        if key != saved && remoteOn { UserDefaults.standard.set(key, forKey: "remoteKey") }
        if let r = remote, r.address != address || r.key != key || r.failed { r.stop(); remote = nil; if r.failed { return tell(nil, say("השלט לא נפתח. ייתכן שתוכנה אחרת תופסת את המקום שלו.", "The remote did not start. Another program may be using its place.")) } }
        if let a = address, remote == nil, let u = Bundle.main.url(forResource: "window", withExtension: "html"), let page = try? Data(contentsOf: u) {
            remote = try? Remote(address: a, key: key, page: page) { [weak self] in self?.fromPhone($0, $1) }
        }
        tell(remote?.link, remoteOn && address == nil ? say("המק לא מחובר לרשת ביתית.", "This Mac is not in a home network.") : "")
    }

    private func tell(_ link: String?, _ problem: String) {
        if remoteLink != link { remoteLink = link }
        if remoteProblem != problem { remoteProblem = problem }
    }

    func newKey() { UserDefaults.standard.set("", forKey: "remoteKey"); keepRemote() }

    /// Only these commands; none of them changes or reads files, except saving the last 30 seconds.
    private func fromPhone(_ action: String, _ value: String) -> [String: Any]? {
        let number = Double(value).flatMap { (0...100).contains($0) ? $0 / 100 : nil }
        switch action {
        case "state": break
        case "live": sharing = value == "1" && !chosen.isEmpty
        case "who": onlyFriends = value == "friends"
        case "theirs": guard let n = number else { return nil }; volume = n
        case "mine": guard let n = number, n >= 0.05 else { return nil }; mine = n
        case "program": guard rows.contains(where: { $0.name == value }) else { return nil }; choose(value)
        case "clip": guard board.find(value) != nil else { return nil }; play(value)
        case "clipstop": stopClips()
        case "clipsave": let c = saveLast(); return phoneState().merging(["saved": c?.id ?? ""]) { $1 }
        case "picture": return ["picture": board.picture(value).map { "data:image/jpeg;base64," + $0.base64EncodedString() } ?? ""]
        default: return nil
        }
        return phoneState()
    }

    private func phoneState() -> [String: Any] {
        ["english": !hebrew, "live": sharing, "status": phoneStatus, "names": listeners, "onlyFriends": onlyFriends, "mine": Int((mine * 100).rounded()), "theirs": Int((volume * 100).rounded()),
         "programs": rows.map { ["exe": $0.name, "name": $0.name, "playing": $0.plays, "on": $0.chosen] as [String: Any] },
         "clips": board.list.map { ["id": $0.id, "name": $0.name, "picture": $0.picture, "seconds": $0.seconds, "playing": playing.contains($0.id)] as [String: Any] }]
    }

    private func tick() {
        let silent = sharing && engine?.running == true && rows.contains { $0.chosen && $0.plays } && (engine?.levels.pointee.musicPeak ?? 0) < 0.0005
        silence = silent ? silence + 1 : 0
        ticks += 1
        if remoteOn && ticks % 5 == 0 { keepRemote() }
        look()
    }

    func look() {
        if looking { return } // starting the sound can call back here
        looking = true
        defer { keepMine(); looking = false }
        guard let friends = Device.named("BlackHole 2ch") else { engine?.stop(); engine = nil; listeners = []; return show(.blackhole, "", false, []) }
        if friends.id != watched { watched = friends.id; watch(friends.id, kAudioDevicePropertyDeviceIsRunningSomewhere) }
        if engine?.friends.id != friends.id { engine?.stop(); engine = Engine(friends: friends, programs: [], onlyFriends: onlyFriends, music: Float(volume)); engine!.levels.pointee.duck = duck }
        let all = Program.all, hearing = all.filter { $0.listens(to: friends) }
        listeners = Array(Set(hearing.map(\.name))).sorted()
        let list = programs(all, except: Set(listeners))
        // Opening the sound before the answer would freeze the window until the user answers.
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined { engine?.stop(); return show(.nothing, say("אשר למק את השימוש במיקרופון", "Allow the microphone when macOS asks"), false, list) }
        if AVCaptureDevice.authorizationStatus(for: .audio) == .denied { engine?.stop(); return show(.microphone, "", false, list) }
        engine!.programs = sharing ? chosen.filter { !listeners.contains($0) } : []
        engine!.onlyFriends = onlyFriends
        if listeners.isEmpty { engine!.stop(); return show(.nothing, sharing ? say("מחכה לדיסקורד או למשחק", "Waiting for Discord or a game") : say("מוכן לשידור", "Ready to share"), false, list) }
        do { try engine!.refresh() } catch { return show(.nothing, say("השמע לא נפתח. מנסה שוב...", "The sound did not start. Trying again..."), false, list) }
        let where_ = listeners.joined(separator: ", ")
        if !sharing { show(.nothing, say("ב־\(where_) שומעים רק את הקול שלך", "\(where_) hears only your voice"), false, list) }
        else if chosen.isEmpty { show(.nothing, say("בחר למטה מה החברים ישמעו", "Choose below what friends will hear"), false, list) }
        else if engine!.levels.pointee.musicPeak < 0.0005 { show(.nothing, say("מחובר. עכשיו תנגן משהו", "Connected. Now play something"), false, list) }
        else { show(.nothing, say("שומעים אותך ב־\(where_)", "Friends hear you in \(where_)"), true, list) }
    }

    /// Also when no call is open: the music must not jump up in the ears when a call ends.
    private func keepMine() {
        let names = chosen.filter { !listeners.contains($0) }
        guard sharing, !onlyFriends, mine < 0.995, need == .nothing, let h = Device.headphones, h.name != "BlackHole 2ch" else { return own.stop() }
        try? own.refresh(names, h, Float(mine))
    }

    private func programs(_ all: [Program], except: Set<String>) -> [Row] {
        var found: [String: Row] = [:]
        for p in all where !except.contains(p.name) && (p.path.hasSuffix(".app") || p.plays) && !p.path.hasPrefix("/System/Library/") && !p.path.hasPrefix("/usr/") {
            found[p.name] = Row(name: p.name, path: p.path, plays: p.plays || found[p.name]?.plays == true, chosen: chosen.contains(p.name))
        }
        for c in chosen where found[c] == nil && !except.contains(c) { found[c] = Row(name: c, path: "", plays: false, chosen: true) }
        return found.values.sorted { ($0.plays ? 0 : 1, $0.name.lowercased()) < ($1.plays ? 0 : 1, $1.name.lowercased()) }
    }

    /// Only what changed, so that an idle window draws nothing.
    private func show(_ need: Need, _ status: String, _ good: Bool, _ rows: [Row]) {
        if self.need != need { self.need = need }
        if self.status != status { self.status = status }
        if self.good != good { self.good = good; changed() }
        phoneStatus = !sharing ? (chosen.isEmpty ? "choose" : "off") : listeners.isEmpty ? "noone" : chosen.isEmpty ? "choose" : engine?.running != true ? "nosound" : good ? "sending" : "silent"
        if self.rows != rows { self.rows = rows }
        if quiet != (silence > 4) { quiet = silence > 4 }
    }
}

struct Card<Content: View>: View {
    @ViewBuilder let content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 10) { content }.frame(maxWidth: .infinity, alignment: .leading).padding(14)
            .background(Color.panel, in: .rect(cornerRadius: 14)).overlay(RoundedRectangle(cornerRadius: 14).stroke(Color.edge))
    }
}

struct Key: ButtonStyle {
    var fill = Color.raised, ink = Color.bright, height = 40.0, font = Font.system(size: 14, weight: .semibold)
    func makeBody(configuration: Configuration) -> some View { Look(style: self, configuration: configuration) }

    /// Lighter under the mouse, pale when there is nothing to press, and long words never touch the edges.
    private struct Look: View {
        let style: Key, configuration: Configuration
        @Environment(\.isEnabled) private var enabled
        @Environment(\.accessibilityReduceMotion) private var still
        @State private var over = false
        var body: some View {
            configuration.label.font(style.font).lineLimit(1).minimumScaleFactor(0.75).padding(.horizontal, 8).foregroundStyle(style.ink)
                .frame(maxWidth: .infinity, minHeight: style.height).background(style.fill, in: .rect(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).fill(Color.bright.opacity(over && enabled ? 0.07 : 0)).allowsHitTesting(false))
                .opacity(!enabled ? 0.45 : configuration.isPressed ? 0.8 : 1).scaleEffect(configuration.isPressed && !still ? 0.97 : 1)
                .animation(still ? nil : .easeOut(duration: 0.12), value: configuration.isPressed).contentShape(.rect).onHover { over = $0 }
        }
    }
}

/// One of a few: the light part slides to the choice, also when the phone chose.
struct Choice: View {
    let titles: [String]
    @Binding var chosen: Int
    var height = 40.0
    @Namespace private var space
    @Environment(\.accessibilityReduceMotion) private var still

    var body: some View {
        HStack(spacing: 6) {
            ForEach(titles.indices, id: \.self) { n in
                Button(titles[n]) { chosen = n }.buttonStyle(Key(fill: .clear, ink: n == chosen ? .back : .dim, height: height))
                    .background { if n == chosen { RoundedRectangle(cornerRadius: 12).fill(Color.bright).matchedGeometryEffect(id: "chosen", in: space) } }
                    .accessibilityAddTraits(n == chosen ? .isSelected : [])
            }
        }.animation(still ? nil : .spring(response: 0.28, dampingFraction: 0.85), value: chosen)
    }
}

struct Main: View {
    @ObservedObject var model: Model

    /// Any size: half a screen, a third, or all of it. Two columns when there is room, and otherwise one.
    var body: some View {
        GeometryReader { box in
            ScrollView { page(min(box.size.width - bar, 1180), box.size.height).frame(maxWidth: .infinity) }
        }
        .frame(minWidth: 400, minHeight: 360).background(Color.back).foregroundStyle(Color.bright).environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight)
        .sheet(item: $model.draft) { Editor(draft: $0, model: model, keys: model.keys) }
        .sheet(isPresented: $model.phoneOpen) { Phone(model: model) }
        .sheet(isPresented: $model.optionsOpen) { Options(model: model, keys: model.keys, updater: model.updater) }
        .sheet(isPresented: $model.helpOpen) { Help(model: model) }
    }

    /// With a mouse the scroll bar takes room of its own.
    private var bar: Double { NSScroller.preferredScrollerStyle == .legacy ? NSScroller.scrollerWidth(for: .regular, scrollerStyle: .legacy) : 0 }

    @ViewBuilder private var more: some View {
        Button(say("שלט מהטלפון", "Phone remote")) { model.phoneOpen = true }.buttonStyle(Key(height: 34))
        Button(say("אפשרויות", "Options")) { model.optionsOpen = true }.buttonStyle(Key(height: 34))
    }

    private func page(_ wide: Double, _ high: Double) -> some View {
        let one = wide < 760, column = one ? wide - 36 : (wide - 50) / 2
        let columns = one ? AnyLayout(VStackLayout(alignment: .leading, spacing: 14)) : AnyLayout(HStackLayout(alignment: .top, spacing: 14))
        return VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 2) {
                HStack {
                    Text(verbatim: "SquadTunes").font(.system(size: 22, weight: .bold))
                    Spacer()
                    if model.need == .nothing && !one { HStack(spacing: 8) { more }.frame(width: 248) }
                }
                if model.need == .nothing {
                    HStack(spacing: 7) {
                        Circle().fill(model.good ? Color.good : model.sharing ? Color.live : Color.raised).frame(width: 9, height: 9).accessibilityHidden(true)
                        Text(model.status).foregroundStyle(model.good ? Color.good : .dim).font(.system(size: 15)).accessibilityIdentifier("status")
                    }
                }
            }
            if model.need == .nothing && one { HStack(spacing: 8) { more } }
            switch model.need {
            case .blackhole: missing
            case .microphone: refused
            case .nothing:
                Button(model.sharing ? say("עצור שידור", "Stop sharing") : say("התחל שידור", "Start sharing")) { model.sharing.toggle() }
                    .buttonStyle(Key(fill: model.sharing ? .raised : .live, ink: model.sharing ? .bright : .ink, height: 64, font: .system(size: 20, weight: .bold)))
                HStack(spacing: 14) {
                    Button(checking) { model.hear() }.buttonStyle(Key())
                    Button(say("איך משתמשים?", "How to use?")) { model.helpOpen = true }.buttonStyle(Key())
                }
                columns {
                    VStack(alignment: .leading, spacing: 14) { controls(one ? 230 : max(230, high - 520)) }.frame(width: column)
                    BoardCard(model: model, board: model.board, across: max(2, Int((column - 20) / 112)), most: one ? 290 : max(290, high - 450)).frame(width: column)
                }
            }
        }
        .padding(18).frame(width: model.need == .nothing ? wide : min(wide, 440))
    }

    private var checking: String {
        switch model.check {
        case "record": return say("מקליט 5 שניות...", "Recording 5 seconds...")
        case "play": return say("עכשיו אתה שומע מה שהם שומעים", "Now you hear what they hear")
        case "nobody": return say("אף משחק או שיחה לא משתמשים עכשיו במיקרופון", "No game or call uses the microphone now")
        default: return say("מה החברים שומעים?", "What do friends hear?")
        }
    }

    private var missing: some View {
        Card {
            Text(say("חסר מיקרופון וירטואלי", "A virtual microphone is missing")).font(.headline)
            Text(say("במק אי אפשר להוסיף מוזיקה למיקרופון רגיל, לכן צריך להתקין פעם אחת את BlackHole 2ch, תוכנה חינמית בקוד פתוח. האוזניות והמיקרופון שלך לא ישתנו.",
                     "macOS can't add music to a regular microphone, so install BlackHole 2ch once. It is free and open source. Your headphones and microphone stay as they are.")).foregroundStyle(Color.dim)
            Button(say("לדף ההורדה של BlackHole", "Open BlackHole's download page")) { open("https://existential.audio/blackhole/") }.buttonStyle(Key(fill: .live, ink: .ink))
            Text(say("אחרי ההתקנה המסך הזה ייעלם לבד. אם לא, הפעל את המק מחדש.", "After you install it, this message goes away. If not, restart your Mac.")).foregroundStyle(Color.dim).font(.footnote)
        }
    }

    private var refused: some View {
        Card {
            Text(say("אין אישור למיקרופון", "No permission to use the microphone")).font(.headline)
            Text(say("בלי האישור החברים לא ישמעו את הקול שלך. הפעל את SquadTunes ברשימה, ופתח אותה שוב.", "Without it friends won't hear your voice. Turn SquadTunes on in the list, and open it again.")).foregroundStyle(Color.dim)
            Button(say("לפתוח את ההגדרות", "Open Settings")) { open("x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone") }.buttonStyle(Key(fill: .live, ink: .ink))
        }
    }

    @ViewBuilder private func controls(_ most: Double) -> some View {
        Choice(titles: [say("כולם שומעים", "Everyone hears"), say("רק החברים", "Only friends")], chosen: Binding { model.onlyFriends ? 1 : 0 } set: { model.onlyFriends = $0 == 1 }).padding(6).background(Color.panel, in: .rect(cornerRadius: 14)).overlay(RoundedRectangle(cornerRadius: 14).stroke(Color.edge))
        Card {
            loud(say("עוצמה אצלי", "Volume for me"), $model.mine, 0.05).disabled(model.onlyFriends).opacity(model.onlyFriends ? 0.45 : 1)
            loud(say("עוצמה אצל החברים", "Volume for friends"), $model.volume, 0)
        }
        Card {
            Text(say("מה החברים ישמעו?", "What will friends hear?")).font(.headline)
            if model.rows.isEmpty { Text(say("נגן משהו, והתוכנה תופיע כאן.", "Play something, and the program appears here.")).foregroundStyle(Color.dim) }
            ScrollView { VStack(spacing: 4) { ForEach(model.rows) { row($0) } } }.frame(height: min(most, max(0, Double(model.rows.count) * 48)))
        }
        if model.quiet {
            Card {
                Text(say("מנגן ולא שומעים? ייתכן שחסר אישור להקלטת שמע המערכת.", "It plays and nothing arrives? The permission to record system audio may be missing.")).foregroundStyle(Color.dim)
                Button(say("לפתוח את ההגדרות", "Open Settings")) { open("x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") }.buttonStyle(Key())
            }
        }
        if model.listeners.isEmpty {
            Card {
                Text(say("פעם אחת בלבד", "Only once")).font(.headline)
                Text(say("בהגדרות השמע של דיסקורד או של המשחק בחר במיקרופון BlackHole 2ch. האוזניות נשארות כמו שהן.", "In the sound settings of Discord or the game choose the microphone BlackHole 2ch. Keep your headphones as they are.")).foregroundStyle(Color.dim)
            }
        }
        Text(say("השאר את SquadTunes פתוחה בזמן שיחה. בלעדיה גם הקול שלך לא עובר.", "Keep SquadTunes open during a call. Without it your voice does not pass either.")).foregroundStyle(Color.dim).font(.footnote)
    }

    @ViewBuilder private func loud(_ title: String, _ value: Binding<Double>, _ least: Double) -> some View {
        HStack { Text(title); Spacer(); Text(verbatim: "\(Int((value.wrappedValue * 100).rounded()))%").foregroundStyle(Color.dim).monospacedDigit() }
        Slider(value: value, in: least...1).tint(.live).accessibilityLabel(title)
    }

    private func row(_ r: Model.Row) -> some View {
        Button { model.choose(r.name) } label: {
            HStack(spacing: 10) {
                Image(nsImage: r.path.isEmpty ? NSImage(named: NSImage.applicationIconName)! : NSWorkspace.shared.icon(forFile: r.path)).resizable().frame(width: 26, height: 26).opacity(r.path.isEmpty ? 0.3 : 1)
                Text(verbatim: r.name).lineLimit(1)
                Spacer()
                if r.plays { Text(say("מנגן", "Playing")).foregroundStyle(Color.good).font(.system(size: 13)) }
                Image(systemName: r.chosen ? "checkmark.circle.fill" : "circle").font(.system(size: 18)).foregroundStyle(r.chosen ? Color.live : .dim)
            }.padding(.horizontal, 10).frame(height: 44).background(r.chosen ? Color.raised : .clear, in: .rect(cornerRadius: 12)).contentShape(.rect)
        }.buttonStyle(.plain).accessibilityLabel(r.name).accessibilityAddTraits(r.chosen ? .isSelected : [])
    }

    private func open(_ link: String) { NSWorkspace.shared.open(URL(string: link)!) }
}

@MainActor final class Delegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let model = Model()
    var window: NSWindow!, item: NSStatusItem!

    func applicationDidFinishLaunching(_ note: Notification) {
        let host = NSHostingController(rootView: Main(model: model))
        host.sizingOptions = .minSize
        window = NSWindow(contentViewController: host)
        window.title = "SquadTunes"
        window.styleMask = [.titled, .closable, .miniaturizable, .resizable]
        window.collectionBehavior = [.fullScreenPrimary, .fullScreenAllowsTiling] // beside a game or Discord in split view
        window.contentMinSize = NSSize(width: 400, height: 360)
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.backgroundColor = .pair(0xf3f1ed, 0x121417)
        window.isReleasedWhenClosed = false
        let room = NSScreen.main?.visibleFrame.size ?? NSSize(width: 1024, height: 700)
        window.setContentSize(NSSize(width: min(858, room.width), height: min(700, room.height - 40)))
        window.center()
        window.setFrameAutosaveName("main") // where and how big it was the last time
        model.dress()
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.image = NSImage(systemSymbolName: "music.note", accessibilityDescription: "SquadTunes")
        item.menu = NSMenu()
        item.menu!.delegate = self
        item.button?.imagePosition = .imageLeading
        model.changed = { [weak self] in self?.mark() }
        model.retitle = { [weak self] in self?.words() }
        model.updater.close = { [weak self] in self?.leave() }
        words()
        model.begin()
        // Opened by the Mac itself when it starts: only the icon.
        let e = NSAppleEventManager.shared().currentAppleEvent
        if e?.eventID == kAEOpenApplication && e?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem { return }
        open()
    }

    /// A green point beside the icon: friends hear you now.
    private func mark() { item.button?.attributedTitle = NSAttributedString(string: model.good ? "●" : "", attributes: [.foregroundColor: NSColor.systemGreen, .font: NSFont.systemFont(ofSize: 9)]) }

    /// For the update, which was already asked for.
    private func leave() {
        model.optionsOpen = false
        for w in NSApp.windows { w.preventsApplicationTerminationWhenModal = false }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { NSApp.terminate(nil) }
    }

    private func words() {
        let bar = NSMenu(), app = NSMenuItem()
        app.submenu = NSMenu()
        app.submenu!.addItem(withTitle: say("לצאת מ־SquadTunes", "Quit SquadTunes"), action: #selector(NSApplication.terminate), keyEquivalent: "q")
        bar.addItem(app)
        // Without this menu copy and paste do not work in the name of a clip.
        let edit = NSMenuItem()
        edit.submenu = NSMenu(title: say("עריכה", "Edit"))
        for (title, action, key) in [(say("גזור", "Cut"), #selector(NSText.cut(_:)), "x"), (say("העתק", "Copy"), #selector(NSText.copy(_:)), "c"),
                                     (say("הדבק", "Paste"), #selector(NSText.paste(_:)), "v"), (say("בחר הכול", "Select all"), #selector(NSText.selectAll(_:)), "a")] {
            edit.submenu!.addItem(withTitle: title, action: action, keyEquivalent: key)
        }
        bar.addItem(edit)
        // macOS adds its own places here: halves, quarters and full screen.
        let place = NSMenuItem()
        place.submenu = NSMenu(title: say("חלון", "Window"))
        for (title, action, key) in [(say("מזעור", "Minimize"), #selector(NSWindow.performMiniaturize(_:)), "m"), (say("הגדלה", "Zoom"), #selector(NSWindow.performZoom(_:)), ""), (say("סגירה", "Close"), #selector(NSWindow.performClose(_:)), "w")] {
            place.submenu!.addItem(withTitle: title, action: action, keyEquivalent: key)
        }
        place.submenu!.addItem(withTitle: say("מסך מלא", "Full screen"), action: #selector(NSWindow.toggleFullScreen(_:)), keyEquivalent: "f").keyEquivalentModifierMask = [.command, .control]
        bar.addItem(place)
        NSApp.mainMenu = bar
        NSApp.windowsMenu = place.submenu
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        menu.addItem(withTitle: say("לפתוח את החלון", "Open the window"), action: #selector(open), keyEquivalent: "").target = self
        menu.addItem(withTitle: model.sharing ? say("עצור שידור", "Stop sharing") : say("התחל שידור", "Start sharing"), action: #selector(toggle), keyEquivalent: "").target = self
        let only = menu.addItem(withTitle: say("רק החברים שומעים", "Only friends hear"), action: #selector(who), keyEquivalent: "")
        only.target = self
        only.state = model.onlyFriends ? .on : .off
        menu.addItem(.separator())
        menu.addItem(withTitle: say("לצאת מ־SquadTunes", "Quit SquadTunes"), action: #selector(NSApplication.terminate), keyEquivalent: "")
    }

    @objc func open() { window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }
    func application(_ app: NSApplication, open urls: [URL]) { if window != nil { open() }; if let u = urls.first(where: \.isFileURL) { model.edit(file: u) } } // dropped on the icon
    @objc func toggle() { model.sharing.toggle() }
    @objc func who() { model.onlyFriends.toggle() }
    // Closing the window must not cut the voice in the middle of a call.
    func applicationShouldTerminateAfterLastWindowClosed(_ app: NSApplication) -> Bool { false }
    func applicationShouldHandleReopen(_ app: NSApplication, hasVisibleWindows: Bool) -> Bool { open(); return true }

    func applicationShouldTerminate(_ app: NSApplication) -> NSApplication.TerminateReply {
        if !model.listeners.isEmpty {
            let a = NSAlert(), where_ = model.listeners.joined(separator: ", ")
            a.messageText = say("לצאת באמצע שיחה?", "Quit during a call?")
            a.informativeText = say("ב־\(where_) יפסיקו לשמוע גם את הקול שלך, עד שתפתח שוב את SquadTunes או תבחר שם את המיקרופון הרגיל.", "\(where_) will stop hearing your voice too, until you open SquadTunes again or choose your usual microphone there.")
            a.addButton(withTitle: say("להישאר", "Stay"))
            a.addButton(withTitle: say("לצאת", "Quit"))
            if a.runModal() == .alertFirstButtonReturn { return .terminateCancel }
        }
        model.end()
        return .terminateNow
    }
}

@MainActor func runWindow() -> Never {
    let app = NSApplication.shared, delegate = Delegate()
    app.delegate = delegate
    app.setActivationPolicy(.regular)
    withExtendedLifetime(delegate) { app.run() }
    exit(0)
}
