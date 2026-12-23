// The window. The microphone is open only while a program listens to the virtual one, and from then the voice always passes.
import AppKit
import AVFoundation
import CoreAudio
import SwiftUI

let hebrew = (UserDefaults.standard.string(forKey: "language") ?? Locale.preferredLanguages.first ?? "en").hasPrefix("he")
func say(_ he: String, _ en: String) -> String { hebrew ? he : en }

extension Color {
    init(_ hex: Int) { self.init(red: Double(hex >> 16) / 255, green: Double(hex >> 8 & 255) / 255, blue: Double(hex & 255) / 255) }
    static let back = Color(0x121417), panel = Color(0x1c1f23), edge = Color(0x282c31), raised = Color(0x32373d), bright = Color(0xf1efea), dim = Color(0xa0a5a8)
    static let live = Color(0xff6b4a), ink = Color(0x1c0e0a), good = Color(0x4ede8c)
}

@MainActor final class Model: ObservableObject {
    struct Row: Equatable, Identifiable { let name, path: String; let plays, chosen: Bool; var id: String { name } }
    enum Need { case nothing, blackhole, microphone }

    @Published private(set) var need = Need.nothing
    @Published private(set) var rows: [Row] = []
    @Published private(set) var status = ""
    @Published private(set) var good = false
    @Published private(set) var quiet = false // the chosen program plays and nothing arrives: maybe there is no permission
    @Published var sharing = false { didSet { look() } }
    @Published var onlyFriends = UserDefaults.standard.bool(forKey: "onlyFriends") { didSet { UserDefaults.standard.set(onlyFriends, forKey: "onlyFriends"); look() } }
    @Published var volume = UserDefaults.standard.object(forKey: "volume") as? Double ?? 0.5 { didSet { UserDefaults.standard.set(volume, forKey: "volume"); engine?.levels.pointee.music = Float(volume) } }
    private(set) var listeners: [String] = []
    private var chosen = UserDefaults.standard.stringArray(forKey: "programs") ?? []
    private var engine: Engine?, timer: Timer?, silence = 0, looking = false, watched = AudioObjectID(0)

    func begin() {
        for s in [kAudioHardwarePropertyProcessObjectList, kAudioHardwarePropertyDefaultInputDevice, kAudioHardwarePropertyDefaultOutputDevice, kAudioHardwarePropertyDevices] { watch(system, s) }
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined { AVCaptureDevice.requestAccess(for: .audio) { _ in Task { @MainActor in self.look() } } }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { _ in MainActor.assumeIsolated { self.tick() } }
        timer?.tolerance = 0.3
        look()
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

    func end() { timer?.invalidate(); engine?.stop() }

    private func tick() {
        let silent = sharing && engine?.running == true && rows.contains { $0.chosen && $0.plays } && (engine?.levels.pointee.musicPeak ?? 0) < 0.0005
        silence = silent ? silence + 1 : 0
        look()
    }

    func look() {
        if looking { return } // starting the sound can call back here
        looking = true
        defer { looking = false }
        guard let friends = Device.named("BlackHole 2ch") else { engine?.stop(); engine = nil; listeners = []; return show(.blackhole, "", false, []) }
        if friends.id != watched { watched = friends.id; watch(friends.id, kAudioDevicePropertyDeviceIsRunningSomewhere) }
        if engine?.friends.id != friends.id { engine?.stop(); engine = Engine(friends: friends, programs: [], onlyFriends: onlyFriends, music: Float(volume)) }
        let all = Program.all, hearing = all.filter { $0.listens(to: friends) }
        listeners = Array(Set(hearing.map(\.name))).sorted()
        let list = programs(all, except: Set(listeners))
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
        if self.good != good { self.good = good }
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
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(font).foregroundStyle(ink).frame(maxWidth: .infinity, minHeight: height).background(fill, in: .rect(cornerRadius: 12))
            .opacity(configuration.isPressed ? 0.7 : 1).contentShape(.rect)
    }
}

struct Main: View {
    @ObservedObject var model: Model

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 2) {
                Text(verbatim: "SquadTunes").font(.system(size: 22, weight: .bold))
                if model.need == .nothing { Text(model.status).foregroundStyle(model.good ? Color.good : .dim).font(.system(size: 15)).accessibilityIdentifier("status") }
            }
            switch model.need {
            case .blackhole: missing
            case .microphone: refused
            case .nothing: controls
            }
        }
        .padding(18).frame(width: 440).frame(maxHeight: .infinity, alignment: .top)
        .background(Color.back).foregroundStyle(Color.bright).environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight).preferredColorScheme(.dark)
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

    @ViewBuilder private var controls: some View {
        Button(model.sharing ? say("עצור שידור", "Stop sharing") : say("התחל שידור", "Start sharing")) { model.sharing.toggle() }
            .buttonStyle(Key(fill: model.sharing ? .raised : .live, ink: model.sharing ? .bright : .ink, height: 64, font: .system(size: 20, weight: .bold)))
        HStack(spacing: 6) {
            side(say("כולם שומעים", "Everyone hears"), false)
            side(say("רק החברים", "Only friends"), true)
        }.padding(6).background(Color.panel, in: .rect(cornerRadius: 14)).overlay(RoundedRectangle(cornerRadius: 14).stroke(Color.edge))
        Card {
            HStack { Text(say("עוצמה אצל החברים", "Volume for friends")); Spacer(); Text(verbatim: "\(Int((model.volume * 100).rounded()))%").foregroundStyle(Color.dim).monospacedDigit() }
            Slider(value: $model.volume, in: 0...1).tint(.live).accessibilityLabel(say("עוצמה אצל החברים", "Volume for friends"))
        }
        Card {
            Text(say("מה החברים ישמעו?", "What will friends hear?")).font(.headline)
            if model.rows.isEmpty { Text(say("נגן משהו, והתוכנה תופיע כאן.", "Play something, and the program appears here.")).foregroundStyle(Color.dim) }
            ScrollView { VStack(spacing: 4) { ForEach(model.rows) { row($0) } } }.frame(height: min(230, max(0, Double(model.rows.count) * 48)))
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

    private func side(_ title: String, _ only: Bool) -> some View {
        let on = model.onlyFriends == only
        return Button(title) { model.onlyFriends = only }.buttonStyle(Key(fill: on ? .bright : .panel, ink: on ? .back : .dim)).accessibilityAddTraits(on ? .isSelected : [])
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
        host.sizingOptions = .preferredContentSize
        window = NSWindow(contentViewController: host)
        window.title = "SquadTunes"
        window.styleMask = [.titled, .closable, .miniaturizable]
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.backgroundColor = NSColor(Color.back)
        window.isReleasedWhenClosed = false
        window.center()
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = NSImage(systemSymbolName: "music.note", accessibilityDescription: "SquadTunes")
        item.menu = NSMenu()
        item.menu!.delegate = self
        let bar = NSMenu(), app = NSMenuItem()
        app.submenu = NSMenu()
        app.submenu!.addItem(withTitle: say("לצאת מ־SquadTunes", "Quit SquadTunes"), action: #selector(NSApplication.terminate), keyEquivalent: "q")
        bar.addItem(app)
        NSApp.mainMenu = bar
        model.begin()
        open()
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        menu.addItem(withTitle: say("לפתוח את החלון", "Open the window"), action: #selector(open), keyEquivalent: "").target = self
        menu.addItem(withTitle: model.sharing ? say("עצור שידור", "Stop sharing") : say("התחל שידור", "Start sharing"), action: #selector(toggle), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: say("לצאת מ־SquadTunes", "Quit SquadTunes"), action: #selector(NSApplication.terminate), keyEquivalent: "")
    }

    @objc func open() { window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }
    @objc func toggle() { model.sharing.toggle() }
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
