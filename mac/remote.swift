// The phone remote: the same page as in the Linux version, only in the home network and only with the secret key. Nothing is sent to the internet.
import AppKit
import CoreImage.CIFilterBuiltins
import Foundation
import Network
import SwiftUI

@MainActor final class Remote {
    static let port: UInt16 = 47800
    let address, key: String
    var link: String { "http://\(host)/#\(key)" }
    private(set) var failed = false
    private let host: String, page: Data, listener: NWListener, command: (String, String) -> [String: Any]?
    private var open = 0

    init(address: String, key: String, page: Data, command: @escaping (String, String) -> [String: Any]?) throws {
        (self.address, self.key, self.page, self.command, host) = (address, key, page, command, "\(address):\(Remote.port)")
        let how = NWParameters.tcp
        how.allowLocalEndpointReuse = true
        how.requiredLocalEndpoint = .hostPort(host: NWEndpoint.Host(address), port: NWEndpoint.Port(rawValue: Remote.port)!)
        listener = try NWListener(using: how)
        listener.stateUpdateHandler = { [weak self] s in if case .failed = s { MainActor.assumeIsolated { self?.failed = true } } }
        listener.newConnectionHandler = { [weak self] c in MainActor.assumeIsolated { self?.take(c) } }
        listener.start(queue: .main)
    }

    func stop() { listener.cancel() }

    private func take(_ c: NWConnection) {
        guard open < 8, case .hostPort(let from, _) = c.endpoint, case .ipv4(let a) = from, Remote.isHome([UInt8](a.rawValue)) else { return c.cancel() }
        open += 1
        c.stateUpdateHandler = { [weak self, weak c] s in
            MainActor.assumeIsolated {
                switch s {
                case .failed: c?.cancel()
                case .cancelled: self?.open -= 1
                default: break
                }
            }
        }
        c.start(queue: .main)
        DispatchQueue.main.asyncAfter(deadline: .now() + 8) { [weak c] in c?.cancel() }
        read(c, Data())
    }

    private func read(_ c: NWConnection, _ before: Data) {
        c.receive(minimumIncompleteLength: 1, maximumLength: 16384) { [weak self] more, _, end, error in
            MainActor.assumeIsolated {
                let all = before + (more ?? Data())
                if let e = all.range(of: Data("\r\n\r\n".utf8)) { self?.answer(c, String(decoding: all[..<e.lowerBound], as: UTF8.self)) }
                else if end || error != nil || all.count > 16384 { c.cancel() } else { self?.read(c, all) }
            }
        }
    }

    private func answer(_ c: NWConnection, _ head: String) {
        let lines = head.components(separatedBy: "\r\n"), first = lines[0].split(separator: " ").map(String.init)
        var headers: [String: String] = [:]
        for l in lines.dropFirst() { if let i = l.firstIndex(of: ":") { headers[l[..<i].lowercased()] = l[l.index(after: i)...].trimmingCharacters(in: .whitespaces) } }
        // Another name for this address means that some web site is trying to reach us through the browser.
        guard first.count == 3, headers["host"] == host, let at = URLComponents(string: first[1]) else { return send(c, 403) }
        if first[0] == "GET" && at.path == "/" { return send(c, 200, "text/html; charset=utf-8", page) }
        if first[0] != "POST" || at.path != "/do" { return send(c, 404) }
        let given = Array((headers["x-key"] ?? "").utf8), right = Array(key.utf8)
        if given.count != right.count || zip(given, right).reduce(0, { $0 | ($1.0 ^ $1.1) }) != 0 {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { MainActor.assumeIsolated { self.send(c, 403) } }
            return
        }
        if (headers["content-length"] ?? "0") != "0" || headers["transfer-encoding"] != nil { return send(c, 413) }
        func part(_ n: String) -> String { at.queryItems?.first { $0.name == n }?.value ?? "" }
        guard let r = command(part("a"), part("v")), let body = try? JSONSerialization.data(withJSONObject: r) else { return send(c, 400) }
        send(c, 200, "application/json; charset=utf-8", body)
    }

    private func send(_ c: NWConnection, _ code: Int, _ kind: String = "text/plain", _ body: Data = Data()) {
        let head = "HTTP/1.1 \(code) \(code == 200 ? "OK" : "No")\r\nContent-Type: \(kind)\r\nContent-Length: \(body.count)\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data: blob:; media-src blob:\r\n\r\n"
        c.send(content: Data(head.utf8) + body, contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { _ in c.cancel() })
    }

    static func isHome(_ a: [UInt8]) -> Bool { a.count == 4 && (a[0] == 10 || a[0] == 127 || (a[0] == 172 && a[1] & 0xf0 == 16) || (a[0] == 192 && a[1] == 168)) }

    /// This Mac's address in the home network, or nil. Nothing is sent.
    static func home() -> String? {
        let s = socket(AF_INET, SOCK_DGRAM, 0)
        defer { close(s) }
        var to = sockaddr_in(), me = sockaddr_in(), size = socklen_t(MemoryLayout<sockaddr_in>.size)
        to.sin_len = UInt8(size); to.sin_family = sa_family_t(AF_INET); to.sin_port = in_port_t(9).bigEndian; inet_pton(AF_INET, "192.0.2.1", &to.sin_addr)
        let ok = withUnsafePointer(to: &to) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(s, $0, size) } }
        guard ok == 0, withUnsafeMutablePointer(to: &me, { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { getsockname(s, $0, &size) } }) == 0 else { return nil }
        let a = withUnsafeBytes(of: me.sin_addr.s_addr) { Array($0) }
        return isHome(a) && a[0] != 127 ? a.map(String.init).joined(separator: ".") : nil
    }

    static func code(_ text: String) -> NSImage? {
        let f = CIFilter.qrCodeGenerator()
        f.message = Data(text.utf8)
        guard let o = f.outputImage?.transformed(by: CGAffineTransform(scaleX: 8, y: 8)), let c = CIContext().createCGImage(o, from: o.extent) else { return nil }
        return NSImage(cgImage: c, size: NSSize(width: o.extent.width, height: o.extent.height))
    }
}

struct Phone: View {
    @ObservedObject var model: Model

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(say("שלט מהטלפון", "Phone remote")).font(.headline)
            Toggle(say("להפעיל את השלט", "Turn the remote on"), isOn: $model.remoteOn).toggleStyle(.switch).tint(.live)
            if !model.remoteProblem.isEmpty { Text(model.remoteProblem).foregroundStyle(Color.dim) }
            if let l = model.remoteLink, let i = Remote.code(l) {
                Image(nsImage: i).interpolation(.none).resizable().frame(width: 200, height: 200).padding(12).background(.white, in: .rect(cornerRadius: 12)).frame(maxWidth: .infinity)
                    .accessibilityLabel(say("קוד לסריקה בטלפון", "Code to scan with the phone"))
                Text(say("סרוק עם מצלמת הטלפון. הטלפון צריך להיות באותו אינטרנט ביתי. הקוד סודי: מי שסרק אותו יכול לשלוט ב־SquadTunes. אם המק שואל אם לאפשר חיבורים נכנסים, אשר.",
                         "Scan with the phone's camera. The phone must be on the same home network. The code is secret: whoever scans it can control SquadTunes. If the Mac asks about incoming connections, allow them.")).foregroundStyle(Color.dim).font(.footnote)
                Button(say("קוד חדש, וניתוק כל הטלפונים", "New code, disconnect all phones")) { model.newKey() }.buttonStyle(Key())
            }
            Button(say("סגור", "Close")) { model.phoneOpen = false }.buttonStyle(Key(fill: .live, ink: .ink))
        }
        .padding(18).frame(width: 360).background(Color.panel).foregroundStyle(Color.bright)
        .environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight).preferredColorScheme(.dark)
    }
}
