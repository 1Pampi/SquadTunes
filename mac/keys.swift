// Shortcuts that work while a game is in front. The system itself calls when one is pressed, so nothing is read and nothing runs meanwhile.
import AppKit
import Carbon.HIToolbox

struct Shortcut: Equatable {
    var code: Int, mods = 0, mouse = false
    static let marks = [(controlKey, "⌃"), (optionKey, "⌥"), (shiftKey, "⇧"), (cmdKey, "⌘")]

    init(_ code: Int, _ mods: Int = 0, mouse: Bool = false) { self.code = code; self.mods = mods; self.mouse = mouse }
    init?(_ saved: Any?) { guard let s = saved as? [Int], s.count == 3 else { return nil }; self.init(s[0], s[1], mouse: s[2] == 1) }
    init(_ e: NSEvent) {
        let f = e.modifierFlags
        mouse = e.type == .otherMouseDown
        code = mouse ? e.buttonNumber : Int(e.keyCode)
        mods = (f.contains(.control) ? controlKey : 0) | (f.contains(.option) ? optionKey : 0) | (f.contains(.shift) ? shiftKey : 0) | (f.contains(.command) ? cmdKey : 0)
    }
    var saved: [Int] { [code, mods, mouse ? 1 : 0] }
    var name: String { Shortcut.marks.filter { mods & $0.0 != 0 }.map(\.1).joined() + (mouse ? say("עכבר \(code + 1)", "Mouse \(code + 1)") : Shortcut.names[code] ?? "\(code)") }

    /// A key that also writes would stop writing everywhere, so it needs another one with it.
    var alone: Bool { !mouse && mods & (controlKey | optionKey | cmdKey) == 0 && !Shortcut.free.contains(code) }
    private static let free = Set([kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10, kVK_F11, kVK_F12, kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19, kVK_F20, kVK_Home, kVK_End, kVK_PageUp, kVK_PageDown, kVK_Help])
    private static let names: [Int: String] = {
        var n = [kVK_Space: "Space", kVK_Return: "↩", kVK_Tab: "⇥", kVK_Delete: "⌫", kVK_ForwardDelete: "⌦", kVK_Home: "Home", kVK_End: "End", kVK_PageUp: "Page Up", kVK_PageDown: "Page Down",
                 kVK_LeftArrow: "←", kVK_RightArrow: "→", kVK_UpArrow: "↑", kVK_DownArrow: "↓", kVK_ANSI_KeypadEnter: "Num ↩", kVK_ANSI_KeypadPlus: "Num +", kVK_ANSI_KeypadMinus: "Num -",
                 kVK_ANSI_KeypadMultiply: "Num *", kVK_ANSI_KeypadDivide: "Num /", kVK_ANSI_KeypadDecimal: "Num ."]
        for (i, c) in "asdfhgzxcv§bqweryt123465=97-80]ou[ip".enumerated() { n[i] = String(c).uppercased() }
        for (c, k) in [("L", 37), ("J", 38), ("'", 39), ("K", 40), (";", 41), ("\\", 42), (",", 43), ("/", 44), ("N", 45), ("M", 46), (".", 47), ("`", 50)] { n[k] = c }
        for (i, k) in [82, 83, 84, 85, 86, 87, 88, 89, 91, 92].enumerated() { n[k] = "Num \(i)" }
        for (i, k) in [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111, 105, 107, 113, 106, 64, 79, 80, 90].enumerated() { n[k] = "F\(i + 1)" }
        return n
    }()
}

@MainActor final class Shortcuts: ObservableObject {
    static let actions = ["toggle", "who", "louder", "quieter", "keep", "stop"]
    private static let usual: [String: Shortcut] = {
        let m = controlKey | optionKey
        return ["toggle": Shortcut(kVK_ANSI_P, m), "who": Shortcut(kVK_ANSI_O, m), "louder": Shortcut(kVK_ANSI_Equal, m), "quieter": Shortcut(kVK_ANSI_Minus, m), "keep": Shortcut(kVK_ANSI_K, m), "stop": Shortcut(kVK_ANSI_Period, m)]
    }()
    @Published private(set) var all: [String: Shortcut] = usual
    @Published private(set) var recording: String?
    @Published private(set) var note = ""
    private var order: [String] = [], held: [EventHotKeyRef] = [], handler: EventHandlerRef?, listener: Any?, mice: [Any] = [], act: (String) -> Void = { _ in }

    init() {
        guard let kept = UserDefaults.standard.dictionary(forKey: "keys") else { return }
        all = kept.compactMapValues { Shortcut($0) }
    }

    func begin(_ act: @escaping (String) -> Void) {
        self.act = act
        var kind = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, me in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            let keys = Unmanaged<Shortcuts>.fromOpaque(me!).takeUnretainedValue(), n = Int(id.id)
            MainActor.assumeIsolated { if keys.order.indices.contains(n) { keys.act(keys.order[n]) } }
            return noErr
        }, 1, &kind, Unmanaged.passUnretained(self).toOpaque(), &handler)
        hold()
    }

    /// Asks the system for the shortcuts, or gives them all back while a new one is chosen.
    private func hold() {
        for h in held { UnregisterEventHotKey(h) }
        for m in mice { NSEvent.removeMonitor(m) }
        (held, mice, order) = ([], [], all.keys.sorted())
        if recording != nil { return }
        var refused: [String] = []
        for (n, name) in order.enumerated() {
            guard let s = all[name], !s.mouse else { continue }
            var h: EventHotKeyRef?
            if RegisterEventHotKey(UInt32(s.code), UInt32(s.mods), EventHotKeyID(signature: 0x53515455, id: UInt32(n)), GetApplicationEventTarget(), 0, &h) == noErr, let h { held.append(h) } else { refused.append(s.name) }
        }
        if !refused.isEmpty { note = say("המק לא נותן את הקיצור \(refused.joined(separator: ", ")). בחר אחר.", "macOS does not allow \(refused.joined(separator: ", ")). Choose another one.") }
        if all.values.contains(where: \.mouse) {
            let look: (NSEvent) -> Void = { e in MainActor.assumeIsolated { let s = Shortcut(e); if let n = self.all.first(where: { $0.value == s })?.key { self.act(n) } } }
            mice = [NSEvent.addGlobalMonitorForEvents(matching: .otherMouseDown, handler: look), NSEvent.addLocalMonitorForEvents(matching: .otherMouseDown) { look($0); return $0 }].compactMap { $0 }
        }
    }

    /// The next key, keys together or mouse button becomes the shortcut. Escape: nothing changes. Backspace: no shortcut.
    func record(_ name: String) {
        if recording != nil { finish(); return }
        recording = name
        note = say("לחץ על מקש פונקציה, צירוף מקשים או כפתור צדדי בעכבר. מקש היציאה מבטל, ומקש המחיקה מסיר את הקיצור.", "Press a function key, keys together, or a side button of the mouse. Escape cancels, and Backspace removes the shortcut.")
        hold()
        listener = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .otherMouseDown]) { e in
            MainActor.assumeIsolated {
                let s = Shortcut(e)
                if !s.mouse && s.mods == 0 && s.code == kVK_Escape { self.finish(); return }
                if !s.mouse && s.mods == 0 && s.code == kVK_Delete { self.set(name, nil); self.finish(); return }
                if s.alone { self.note = say("המקש הזה גם כותב. הוסף לו \u{2068}⌃\u{2069}, \u{2068}⌥\u{2069} או \u{2068}⌘\u{2069}.", "This key also writes. Add ⌃, ⌥ or ⌘ to it."); return }
                for (other, o) in self.all where o == s { self.all[other] = nil } // one shortcut does one thing
                self.set(name, s)
                self.finish()
            }
            return nil
        }
    }

    func finish() {
        if let l = listener { NSEvent.removeMonitor(l) }
        (listener, recording, note) = (nil, nil, "")
        hold()
    }

    private func set(_ name: String, _ s: Shortcut?) { all[name] = s; save() }
    private func save() { UserDefaults.standard.set(all.mapValues(\.saved), forKey: "keys") }
    func forget(_ name: String) { if all[name] != nil { set(name, nil); hold() } }

    func reset() {
        for a in Shortcuts.actions { let u = Shortcuts.usual[a]!; for (other, o) in all where o == u { all[other] = nil }; all[a] = u }
        note = ""
        save()
        hold()
    }
}
