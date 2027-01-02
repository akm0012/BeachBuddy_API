import SwiftUI

struct ToolboxView: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot

    var body: some View {
        ScrollView {
            HStack(alignment: .top, spacing: 16) {
                VStack(spacing: 16) {
                    Card {
                        SectionTitle("V2 network", symbol: "antenna.radiowaves.left.and.right")
                        Picker("V2 network", selection: Binding(get: { state.network }, set: { mode in
                            model.send(Command(.network, name: mode.rawValue))
                        })) {
                            ForEach(Network.allCases) { mode in Text(mode.title).tag(mode) }
                        }
                        .pickerStyle(.segmented).labelsHidden().disabled(model.busy)
                        Hint("Delay V2 requests or return 503 with a 30-second retry hint. Applies to all connected clients. Scalar and the inspector stay available.")
                    }
                    Card {
                        SectionTitle("Beach clock", symbol: "clock.arrow.circlepath")
                        InfoLine(label: "Beach day", value: BeachTime.display(state.board.dayStart, format: "EEE, MMM d, yyyy"))
                        Hint("Jump to 12:01 AM Eastern. Open requests stay on the board. Yesterday’s completions remain in storage. Sign-in time stays real.")
                        HStack {
                            Button("Next day") { model.send(Command(.nextDay)) }.buttonStyle(.coast(.primary))
                            Button("Use real time") { model.send(Command(.realTime)) }
                                .buttonStyle(.coast()).disabled(!state.shifted)
                        }
                        .disabled(model.busy)
                    }
                    Card {
                        SectionTitle("Replay a create", symbol: "arrow.triangle.2.circlepath")
                        Hint("Reuse the original caller and key. A failed create can now succeed. Replaying a saved create within 24 hours of board time adds no new revision.")
                        if let last = state.lastCreate {
                            Text(last).font(.round(14, .bold)).lineLimit(2)
                        }
                        Button("Replay request") { model.send(Command(.retry)) }
                            .buttonStyle(.coast()).disabled(state.lastCreate == nil || model.busy)
                            .help(state.lastCreate == nil ? "Create a request in Lookout first" : "Retry with the original key")
                    }
                }
                VStack(spacing: 16) {
                    Card {
                        SectionTitle("Reset sandbox", symbol: "arrow.counterclockwise")
                        PresetChoices()
                    }
                    Card {
                        SectionTitle("Database", symbol: "externaldrive.fill")
                        InfoLine(label: "Storage", value: "SQLite · in memory")
                        InfoLine(label: "Revision", value: "\(state.board.revision)")
                        InfoLine(label: "Create receipts", value: "\(state.receipts)")
                        InfoLine(label: "Removed requests", value: "\(state.removed)")
                        InfoLine(label: "Simulated notifications", value: "\(state.notifications)")
                        Hint("Closing Lookout discards the entire sandbox. Nothing is sent to SMS or push providers.")
                    }
                }
            }
            .padding(24)
        }
    }
}

struct PresetChoices: View {
    @Environment(LookoutModel.self) private var model
    var body: some View {
        ForEach(Preset.allCases) { preset in
            Button { model.reset(preset) } label: {
                HStack(spacing: 12) {
                    Image(systemName: preset.symbol).font(.system(size: 19))
                        .foregroundStyle(Ink.teal).frame(width: 35)
                    VStack(alignment: .leading, spacing: 4) {
                        Text(preset.title).font(.round(14, .bold))
                        Hint(preset.detail).multilineTextAlignment(.leading)
                    }
                    Spacer(minLength: 0)
                    Image(systemName: "chevron.right").font(.round(11, .bold)).foregroundStyle(Ink.slate)
                }
                .padding(12)
                .background(Ink.page, in: RoundedRectangle(cornerRadius: 12))
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(model.busy || model.state == nil)
            .help("Reset this local server to \(preset.title)")
        }
    }
}

struct Hint: View {
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View {
        Text(text).font(.round(12, .medium)).lineSpacing(2).foregroundStyle(Ink.slate)
            .fixedSize(horizontal: false, vertical: true)
    }
}
