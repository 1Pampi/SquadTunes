// The options, and the page that shows which step is still missing.
import AppKit
import ServiceManagement
import SwiftUI

struct Options: View {
    @ObservedObject var model: Model
    @ObservedObject var keys: Shortcuts
    @ObservedObject var updater: Updater
    @State private var shared = false

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(say("אפשרויות", "Options")).font(.headline)
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    Card {
                        Picker(say("מיקרופון", "Microphone"), selection: $model.microphone) {
                            Text(say("ברירת המחדל של המק", "The Mac's usual one")).tag("")
                            ForEach(model.microphones, id: \.uid) { Text(verbatim: $0.name).tag($0.uid) }
                        }.pickerStyle(.menu)
                        line(say("להנמיך מוזיקה כשאני מדבר", "Lower music while I speak"), $model.duck)
                        line(say("צליל קטן בלחיצה על קיצור", "Small sound for shortcuts"), $model.cue)
                        line(say("לפתוח יחד עם המק", "Open with the Mac"), $model.startup)
                        line(say("להתחיל לשדר לבד כשנפתח", "Start sharing when opened"), $model.autoLive)
                        if !model.startupProblem.isEmpty { Text(model.startupProblem).foregroundStyle(Color.dim).font(.footnote) }
                        Choice(titles: ["עברית", "English"], chosen: Binding { hebrew ? 0 : 1 } set: { model.speak(hebrew: $0 == 0) }, height: 34)
                        Choice(titles: [say("כמו המק", "Like the Mac"), say("כהה", "Dark"), say("בהיר", "Light")], chosen: $model.theme, height: 34)
                    }
                    Card {
                        HStack {
                            Text(say("קיצורים", "Shortcuts")).font(.headline)
                            Spacer()
                            Button(say("איפוס", "Reset")) { keys.reset() }.buttonStyle(Key(height: 28, font: .system(size: 12))).frame(width: 80)
                        }
                        ForEach(Shortcuts.actions, id: \.self) { a in
                            HStack { Text(title(a)); Spacer(); KeyButton(keys: keys, name: a, title: title(a)).frame(width: 150) }
                        }
                        if !keys.note.isEmpty { Text(keys.note).foregroundStyle(Color.dim).font(.footnote).fixedSize(horizontal: false, vertical: true) }
                    }
                    Card {
                        Text(updater.words).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
                        HStack(spacing: 8) {
                            Button(updater.ready ? say("לעדכן עכשיו", "Update now") : say("בדיקת עדכון", "Check for an update")) { updater.press() }.buttonStyle(Key()).disabled(updater.busy)
                            Button(shared ? say("ההודעה הועתקה", "Message copied") : say("שיתוף לחברים", "Share with friends")) { share() }.buttonStyle(Key())
                        }
                        if [.damaged, .failed, .place].contains(updater.phase) {
                            Button(say("לדף ההורדה", "Open the download page")) { NSWorkspace.shared.open(URL(string: "https://github.com/1Pampi/SquadTunes/blob/main/mac/README.md")!) }.buttonStyle(Key())
                        }
                    }
                }
            }.frame(height: 560)
            Button(say("סגור", "Close")) { model.optionsOpen = false }.buttonStyle(Key(fill: .live, ink: .ink))
        }
        .padding(18).frame(width: 440).background(Color.back).foregroundStyle(Color.bright)
        .environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight)
        .onDisappear { if keys.recording != nil { keys.finish() } }
    }

    private func line(_ title: String, _ on: Binding<Bool>) -> some View {
        HStack { Text(title); Spacer(); Toggle(title, isOn: on).labelsHidden().toggleStyle(.switch).tint(.live) }
    }

    private func title(_ action: String) -> String {
        switch action {
        case "toggle": return say("הפעלה וכיבוי", "Start and stop")
        case "who": return say("מי שומע", "Who hears")
        case "louder": return say("מוזיקה חזקה יותר", "Louder music")
        case "quieter": return say("מוזיקה חלשה יותר", "Quieter music")
        case "keep": return say("לשמור 30 שניות", "Keep 30 seconds")
        default: return say("לעצור את הקטעים", "Stop the clips")
        }
    }

    private func share() {
        NSPasteboard.general.clearContents()
        shared = NSPasteboard.general.setString(say("SquadTunes: חברים שומעים את המוזיקה שלי בזמן משחק. חינם, ל־Windows, למק וללינוקס.\nהורדה: ", "SquadTunes: friends hear my music while we play. Free, for Windows, Mac and Linux.\nDownload: ") + "https://github.com/1Pampi/SquadTunes", forType: .string)
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { shared = false }
    }
}

/// Shows a shortcut, and a press replaces it.
struct KeyButton: View {
    @ObservedObject var keys: Shortcuts
    let name, title: String
    var body: some View {
        let on = keys.recording == name
        Button { keys.record(name) } label: { Text(verbatim: on ? say("לחץ על מקש...", "Press a key...") : keys.all[name]?.name ?? say("בחר קיצור", "Choose")).environment(\.layoutDirection, .leftToRight) }
            .buttonStyle(Key(fill: on ? .live : .raised, ink: on ? .ink : .bright, height: 32, font: .system(size: 13, weight: .semibold))).accessibilityLabel(title + ": " + (keys.all[name]?.name ?? ""))
    }
}

struct Help: View {
    @ObservedObject var model: Model

    var body: some View {
        let plays = model.rows.filter(\.plays).map(\.name), on = model.rows.filter(\.chosen), good = on.contains(where: \.plays), names = model.listeners.joined(separator: ", ")
        VStack(alignment: .leading, spacing: 14) {
            Text(say("איך משתמשים?", "How to use?")).font(.headline)
            step(1, !plays.isEmpty, say("נגן שיר בדפדפן או בנגן", "Play a song in a browser or player"), plays.isEmpty ? say("כרגע שום דבר לא מנגן", "Nothing is playing now") : say("מנגן עכשיו: ", "Playing now: ") + plays.joined(separator: ", "))
            step(2, good, say("סמן אותו תחת \"מה החברים ישמעו?\"", "Choose it under \"What will friends hear?\""),
                 on.isEmpty ? say("עוד לא סימנת כלום", "Nothing is chosen yet") : good ? say("מסומן: ", "Chosen: ") + on.map(\.name).joined(separator: ", ") : say("סימנת תוכנה שלא מנגנת עכשיו", "The program you chose is not playing now"))
            step(3, !names.isEmpty, say("בחר בדיסקורד או במשחק במיקרופון BlackHole 2ch, והיכנס לשיחה", "In Discord or the game choose the microphone BlackHole 2ch, and join a call"), names.isEmpty ? say("אף משחק או שיחה לא משתמשים בו עכשיו", "No game or call uses it now") : say("מחובר: ", "Connected: ") + names)
            step(4, model.sharing, say("לחץ \"התחל שידור\"", "Press \"Start sharing\""), model.sharing ? say("השידור פועל", "Sharing is on") : say("השידור כבוי, אז החברים שומעים רק אותך", "Sharing is off, so friends hear only you"))
            step(5, model.good, say("בדוק עם \"מה החברים שומעים?\"", "Check with \"What do friends hear?\""), model.good ? say("מוזיקה יוצאת אל החברים עכשיו", "Music is going out to friends now") : say("עוד לא יוצאת מוזיקה אל החברים", "No music is going out to friends yet"))
            Text(say("הכול ירוק ועדיין לא שומעים? בדיסקורד כבה את סינון הרעשים, את ביטול ההד ואת כיוון הרגישות האוטומטי, כי הם חותכים מוזיקה. במשחק עם \"לחץ כדי לדבר\" המוזיקה עוברת רק כשהמקש לחוץ.",
                     "All green and still not heard? In Discord turn off noise suppression, echo cancellation and automatic input sensitivity, because they cut music. In a game with push-to-talk, the music passes only while the key is held."))
                .foregroundStyle(Color.dim).font(.footnote).fixedSize(horizontal: false, vertical: true)
            Button(say("סגור", "Close")) { model.helpOpen = false }.buttonStyle(Key(fill: .live, ink: .ink))
        }
        .padding(18).frame(width: 460).background(Color.panel).foregroundStyle(Color.bright)
        .environment(\.layoutDirection, hebrew ? .rightToLeft : .leftToRight)
    }

    private func step(_ n: Int, _ done: Bool, _ what: String, _ now: String) -> some View {
        HStack(alignment: .top, spacing: 12) {
            Text(verbatim: done ? "✓" : "\(n)").font(.system(size: 17, weight: .bold)).foregroundStyle(done ? Color.ink : .bright).frame(width: 34, height: 34).background(done ? Color.good : .raised, in: .circle)
            VStack(alignment: .leading, spacing: 2) { Text(what).fixedSize(horizontal: false, vertical: true); Text(verbatim: now).foregroundStyle(Color.dim).font(.system(size: 13)).lineLimit(2) }
        }.accessibilityElement(children: .combine)
    }
}
