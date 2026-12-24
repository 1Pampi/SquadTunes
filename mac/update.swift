// Updates SquadTunes from its own GitHub releases. Uses the internet only when the user presses the button.
import AppKit
import CryptoKit

@MainActor final class Updater: ObservableObject {
    enum Phase { case idle, checking, newest, found, loading, restart, offline, damaged, place, call, failed }
    private enum Trouble: Error { case damaged }
    @Published private(set) var phase = Phase.idle
    private(set) var found = (number: 0, print: "")
    var inCall: () -> Bool = { false }, sharing: () -> Bool = { false }, close: () -> Void = {}
    static let mine = Int(fact("CFBundleVersion")) ?? 0
    private nonisolated static let name = "SquadTunes-mac.zip", most = 60 << 20

    private static func fact(_ key: String) -> String { Bundle.main.object(forInfoDictionaryKey: key) as? String ?? "" }

    var words: String {
        switch phase {
        case .idle: return say("גרסת ניסיון ", "Trial version ") + "\(Updater.mine)"
        case .checking: return say("בודק...", "Checking...")
        case .newest: return say("יש לך את הגרסה הכי חדשה.", "You have the newest version.")
        case .found: return say("יש גרסה חדשה: \(found.number). אחרי העדכון המק עשוי לשאול שוב על המיקרופון ועל הקלטת השמע.", "There is a new version: \(found.number). After the update macOS may ask again about the microphone and the recording of audio.")
        case .loading: return say("מוריד ובודק...", "Downloading and checking...")
        case .restart: return say("נפתח מחדש...", "Opening again...")
        case .offline: return say("אין חיבור לשרת. נסה שוב.", "Can't reach the server. Try again.")
        case .damaged: return say("הקובץ לא תקין, לא עדכנתי.", "The file is damaged, so nothing was updated.")
        case .place: return say("אי אפשר לעדכן מהתיקייה הזאת. גרור את SquadTunes לתיקיית היישומים ופתח אותה משם.", "It can't be updated in this folder. Drag SquadTunes to Applications and open it from there.")
        case .call: return say("קודם סיים את השיחה: בזמן העדכון הקול שלך לא עובר.", "Finish the call first: your voice does not pass during the update.")
        case .failed: return say("העדכון לא הצליח. הגרסה שלך נשארה כמו שהיא.", "The update did not work. Your version stays as it is.")
        }
    }
    var busy: Bool { [.checking, .loading, .restart].contains(phase) }
    var ready: Bool { found.number > Updater.mine }

    /// The first press looks, the second installs.
    func press() {
        if busy { return }
        if ready && inCall() { phase = .call; return }
        let install = ready
        phase = install ? .loading : .checking
        Task {
            do { if install { try await self.install() } else { try await check() } }
            catch is URLError { phase = .offline } catch is Trouble { phase = .damaged; found = (0, "") } catch { phase = .failed }
        }
    }

    private func check() async throws {
        let list = try await Updater.get(Updater.fact("SquadTunesReleases"))
        found = try Updater.newest(list)
        phase = ready ? .found : .newest
    }

    private nonisolated static func get(_ address: String) async throws -> Data {
        guard let u = URL(string: address) else { throw Trouble.damaged }
        var r = URLRequest(url: u, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
        r.setValue("SquadTunes", forHTTPHeaderField: "User-Agent")
        let (data, answer) = try await URLSession.shared.data(for: r)
        if let h = answer as? HTTPURLResponse, h.statusCode != 200 { throw URLError(.badServerResponse) }
        if data.count > most { throw Trouble.damaged }
        return data
    }

    /// The newest version for Mac. A release without the file's fingerprint does not count.
    nonisolated static func newest(_ data: Data) throws -> (Int, String) {
        guard let all = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else { throw Trouble.damaged }
        var best = (0, "")
        for r in all where r["draft"] as? Bool != true {
            guard let tag = r["tag_name"] as? String, tag.hasPrefix("mac-trial-"), let n = Int(tag.dropFirst(10)), n > best.0 else { continue }
            for a in r["assets"] as? [[String: Any]] ?? [] where a["name"] as? String == name {
                if let d = a["digest"] as? String, d.range(of: "^sha256:[0-9a-f]{64}$", options: .regularExpression) != nil { best = (n, String(d.dropFirst(7))) }
            }
        }
        return best
    }

    /// The new version is checked beside the old one. The old one steps aside only then, and returns if anything goes wrong.
    private func install() async throws {
        let app = Bundle.main.bundleURL, files = FileManager.default, number = found.number
        if app.path.contains("/AppTranslocation/") || access(app.deletingLastPathComponent().path, W_OK) != 0 { phase = .place; return }
        let data = try await Updater.get(Updater.fact("SquadTunesFile").replacingOccurrences(of: "NUMBER", with: "\(number)"))
        if SHA256.hash(data: data).map({ String(format: "%02x", $0) }).joined() != found.print { throw Trouble.damaged }
        let folder = try files.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: app, create: true)
        var keep = false
        defer { if !keep { try? files.removeItem(at: folder) } }
        let zip = folder.appendingPathComponent("new.zip"), out = folder.appendingPathComponent("new"), new = out.appendingPathComponent("SquadTunes.app"), old = folder.appendingPathComponent("old.app")
        try data.write(to: zip)
        guard await Updater.run("/usr/bin/ditto", "-x", "-k", zip.path, out.path), await Updater.run("/usr/bin/codesign", "--verify", "--deep", "--strict", new.path),
              let b = Bundle(url: new), b.bundleIdentifier == Bundle.main.bundleIdentifier, b.object(forInfoDictionaryKey: "CFBundleVersion") as? String == "\(number)" else { throw Trouble.damaged }
        if inCall() { phase = .call; return } // it began meanwhile
        try files.moveItem(at: app, to: old)
        do { try files.moveItem(at: new, to: app) } catch { keep = true; try files.moveItem(at: old, to: app); keep = false; throw error }
        keep = true
        let wait = Process()
        wait.executableURL = URL(fileURLWithPath: "/bin/sh")
        wait.arguments = ["-c", """
            for i in $(seq 150); do kill -0 "$1" 2> /dev/null || break; sleep 0.1; done
            again() { for i in $(seq 20); do "$2" "$1" && return 0; sleep 0.5; done; return 1; } # just after closing, macOS may refuse to open for a moment
            if again "$2" "$4"; then rm -rf "$3"; else mv "$2" "$3/bad.app" && mv "$3/old.app" "$2" && again "$2" "$4"; fi
            """, "sh", "\(getpid())", app.path, folder.path, "/usr/bin/open"]
        do { try wait.run() } catch { try files.moveItem(at: app, to: new); try files.moveItem(at: old, to: app); keep = false; throw error }
        UserDefaults.standard.set(sharing(), forKey: "again")
        phase = .restart
        close()
    }

    private nonisolated static func run(_ program: String, _ arguments: String...) async -> Bool {
        await withCheckedContinuation { done in
            let p = Process()
            p.executableURL = URL(fileURLWithPath: program)
            p.arguments = arguments
            p.standardError = FileHandle.nullDevice
            p.terminationHandler = { done.resume(returning: $0.terminationStatus == 0) }
            do { try p.run() } catch { p.terminationHandler = nil; done.resume(returning: false) }
        }
    }
}
