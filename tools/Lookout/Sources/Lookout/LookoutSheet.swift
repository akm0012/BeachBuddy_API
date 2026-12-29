import SwiftUI

struct LookoutSheet: View {
    @Environment(LookoutModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    let sheet: Sheet

    private var title: String {
        switch sheet {
        case .compose(let item): item == nil ? "New request" : "Edit request"
        case .score: "Set Volley wins"
        case .payload(let name, _): name
        case .exchange: "Request details"
        case .presets: "Reset sandbox"
        case .guide: "Connect a client"
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 17) {
            HStack {
                Text(title).font(.round(23, .heavy)).lineLimit(2)
                Spacer()
                Button { dismiss() } label: {
                    Image(systemName: "xmark.circle.fill").font(.system(size: 21)).foregroundStyle(Ink.faint)
                }.buttonStyle(.plain).keyboardShortcut(.cancelAction).disabled(model.busy)
                    .accessibilityLabel("Close")
            }
            switch sheet {
            case .compose(let item): EditForm(item: item)
            case .score(let member): EditForm(member: member)
            case .presets:
                Hint("Choose a fresh database. Each option asks for confirmation before replacing local data.")
                PresetChoices()
            case .guide: ConnectionGuide()
            case .exchange(let row):
                Card {
                    Text("\(row.method) \(row.path)").font(.mono(13)).textSelection(.enabled)
                    Divider()
                    InfoLine(label: "HTTP status", value: "\(row.status)")
                    InfoLine(label: "Duration", value: "\(row.milliseconds) ms")
                    InfoLine(label: "Received", value: BeachTime.display(row.at, format: "MMM d, h:mm:ss a") + " ET")
                    InfoLine(label: "Source", value: row.fromApp ? "Lookout" : "External client")
                    InfoLine(label: "Caller", value: model.state?.member(row.memberId)?.name ?? "Unidentified")
                    if let shared = row.shared { InfoLine(label: "Mode", value: shared ? "Shared" : "Personal") }
                    if let notification = row.notification { InfoLine(label: "Simulated event", value: notification) }
                }
                Hint("This trace keeps metadata only. Inspect the current V2 payload on the Beach List.")
            case .payload(_, let json):
                HStack {
                    Tag("V2 JSON")
                    Text("Current board snapshot").font(.round(12, .medium)).foregroundStyle(Ink.slate)
                    Spacer()
                    Button {
                        model.copy(json, "JSON copied")
                    } label: { Label("Copy JSON", systemImage: "doc.on.doc") }
                        .buttonStyle(.coast(.primary, compact: true))
                }
                ScrollView([.vertical, .horizontal]) {
                    Text(json).font(.mono(12)).textSelection(.enabled).foregroundStyle(Color(hex: 0xCDFBEA))
                        .padding(16)
                }
                .frame(maxWidth: .infinity).frame(height: 380)
                .background(Ink.navy, in: RoundedRectangle(cornerRadius: 14)).clipShape(RoundedRectangle(cornerRadius: 14))
            }
            if model.busy { ProgressView().controlSize(.small) }
            if let notice = model.notice, notice.error {
                NoticeView(notice: notice)
            }
        }
        .padding(26)
        .frame(width: width)
        .background(Ink.page)
        .tint(Ink.teal).foregroundStyle(Ink.navy)
        .font(.round(13, .medium))
        .interactiveDismissDisabled(model.busy)
        .confirmationAlert(enabled: true)
        .overlay(alignment: .bottom) {
            if let notice = model.notice, !notice.error {
                NoticeView(notice: notice).padding(.horizontal, 16).padding(.bottom, 8)
            }
        }
        .onAppear { model.notice = nil }
        .onDisappear { model.confirmation = nil }
    }

    var width: CGFloat {
        switch sheet {
        case .payload: 648
        case .guide: 560
        default: 454
        }
    }
}

private struct EditForm: View {
    @Environment(LookoutModel.self) private var model
    let item: Item?
    let member: Member?
    @State private var name: String
    @State private var amount: String
    @FocusState private var focused: Bool

    init(item: Item? = nil, member: Member? = nil) {
        self.item = item
        self.member = member
        _name = State(initialValue: item?.name ?? "")
        _amount = State(initialValue: String(member?.wins ?? item?.quantity ?? 1))
    }

    private var limit: ClosedRange<Int> { member == nil ? 1...99 : 0...999 }
    private var number: Int? { Int(amount) }
    private var trimmed: String { name.trimmingCharacters(in: .whitespacesAndNewlines) }
    private var valid: Bool {
        guard let number, limit.contains(number) else { return false }
        return member != nil || Item.valid(name, quantity: number)
    }

    var body: some View {
        if let member {
            HStack {
                Avatar(member: member)
                SectionTitle(member.name)
                Spacer()
                Tag("Legacy score")
            }
        } else {
            Label("\(model.actor)  ·  \(model.device)", systemImage: model.shared ? "ipad.landscape" : "iphone")
                .foregroundStyle(Ink.teal).font(.round(14, .bold))
            VStack(alignment: .leading, spacing: 7) {
                HStack {
                    Text("Item name").fontWeight(.bold)
                    Spacer()
                    Text("\(trimmed.utf16.count) / 50").foregroundStyle(trimmed.utf16.count > 50 ? Ink.red : Ink.slate)
                }
                TextField("e.g. Lime popsicles", text: $name).textFieldStyle(.roundedBorder)
                    .controlSize(.large).focused($focused).accessibilityLabel("Item name")
            }
        }
        HStack(spacing: 10) {
            Text(member == nil ? "Quantity" : "Wins").fontWeight(.bold)
            Spacer()
            Text("\(limit.lowerBound)–\(limit.upperBound)").foregroundStyle(Ink.slate)
            TextField("Count", text: $amount)
                .textFieldStyle(.roundedBorder).controlSize(.large)
                .multilineTextAlignment(.center).frame(width: 74)
                .accessibilityLabel(member == nil ? "Quantity" : "Wins")
            Stepper("Amount", value: Binding(
                get: { number ?? limit.lowerBound }, set: { amount = String($0) }
            ), in: limit).labelsHidden()
        }
        if let item { Hint("Saving uses version \(item.version). A newer edit from another client will be protected.") }
        if member != nil { Hint("The local API will simulate a score notification. No message leaves the sandbox.") }
        Button {
            guard let number, valid else { return }
            if let member {
                model.send(Command(.score, id: member.scoreId, quantity: number))
            } else {
                model.send(Command(item == nil ? .create : .edit, id: item?.id, name: trimmed,
                                   quantity: number, version: item?.version))
            }
        } label: {
            Text(member != nil ? "Set wins" : item == nil ? "Add request" : "Save changes")
                .frame(maxWidth: .infinity)
        }
        .keyboardShortcut(.defaultAction)
        .buttonStyle(.coast(.primary))
        .disabled(!valid || model.busy)
        .onAppear { focused = true }
    }
}

private struct ConnectionGuide: View {
    @Environment(LookoutModel.self) private var model
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Hint("Lookout owns this Mac’s isolated API. Keep this window open. Use debug builds and synthetic sign-ins only.")
            SectionTitle("iOS Simulator & Postman", symbol: "iphone")
            CodeLine(text: LocalHost.address)
            Hint("Use this base URL. With the Beach Buddy API v2 collection, choose Beach day before a full run.")
            SectionTitle("Android emulator or USB device", symbol: "ipad.landscape")
            CodeLine(text: "adb reverse tcp:30092 tcp:30092")
            Hint("Run with one authorized device selected, then use the same localhost URL. Keep cleartext HTTP exceptions limited to local debug builds.")
            SectionTitle("Synthetic sign-in", symbol: "person.crop.circle")
            CodeLine(text: "POST /api/v2/sessions?mode=personal")
            Hint("For a tablet, use shared. Send a Bearer alias from Crew & scores with no body. Keep that bearer and add the returned sessionProof as X-Beach-Session on later calls. Reset if the alias expires or was already used.")
        }
    }
}

private struct CodeLine: View {
    let text: String
    var body: some View {
        HStack {
            Text(text).font(.mono(13)).textSelection(.enabled)
            Spacer()
            CopyButton(value: text, label: "Copy snippet").foregroundStyle(Ink.teal)
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
        .background(.white, in: RoundedRectangle(cornerRadius: 9))
        .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(Ink.line))
    }
}
