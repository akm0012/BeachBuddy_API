import SwiftUI

struct CrewView: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                HStack {
                    SectionTitle("Volley wins", symbol: "trophy.fill")
                    Spacer()
                    Tag("Legacy scores", Ink.slate, Ink.line)
                    Tag(state.notifications == 1 ? "1 simulated notification" : "\(state.notifications) simulated notifications")
                }
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 15), count: 3), spacing: 15) {
                    ForEach(state.members.sorted { $0.wins == $1.wins ? $0.name < $1.name : $0.wins > $1.wins }) { member in
                        Card(inset: 17) {
                            HStack(spacing: 10) {
                                Avatar(member: member)
                                VStack(alignment: .leading, spacing: 1) {
                                    Text(member.name).font(.round(16, .bold))
                                    HStack(spacing: 2) {
                                        Text(member.alias).font(.mono(11)).foregroundStyle(Ink.slate)
                                        CopyButton(value: member.alias, label: "Copy synthetic alias")
                                    }
                                }
                                Spacer(minLength: 0)
                                Text("\(member.wins)").font(.round(29, .heavy)).foregroundStyle(Ink.teal)
                                    .monospacedDigit().contentTransition(.numericText())
                            }
                            InfoLine(label: "Member ID", value: member.id, copy: true)
                            HStack {
                                Button {
                                    model.caller = member.number
                                    model.page = .board
                                } label: {
                                    Text("Act as").frame(maxWidth: .infinity)
                                }.buttonStyle(.coast(.secondary, compact: true))
                                Button {
                                    model.sheet = .score(member)
                                } label: {
                                    Text("Set wins").frame(maxWidth: .infinity)
                                }.buttonStyle(.coast(.primary, compact: true))
                            }
                        }
                    }
                }
                Text("Use each synthetic alias once per sandbox for manual sign-in. Lookout signs in separately. Score changes run through the local legacy route with delivery disabled.")
                    .font(.round(12, .medium)).foregroundStyle(Ink.slate).lineSpacing(3)
            }
            .padding(26)
        }
    }
}

struct SessionsView: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    @State private var includeRevoked = false
    var body: some View {
        CallerBar(state: state) {
            Button {
                model.send(Command(.connect))
            } label: {
                Label("Connect \(model.device.lowercased())", systemImage: "link")
            }
            .buttonStyle(.coast(.primary)).help("Start or verify this member’s Lookout session")
        }
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 12) {
                HStack {
                    SectionTitle("Active sessions", state.active.count)
                    Spacer()
                    Toggle("Show revoked", isOn: $includeRevoked).toggleStyle(.switch).controlSize(.small)
                }
                .padding(.bottom, 5)
                let visible = includeRevoked ? state.sessions : state.active
                if visible.isEmpty {
                    if state.sessions.isEmpty {
                        Island(icon: "iphone.gen3", title: "No sessions yet",
                               hint: "Connect a phone or tablet above, sign in with Postman or make a Beach List change.")
                    } else {
                        Island(icon: "iphone.gen3", title: "No active sessions",
                               hint: "Connect a device or turn on Show revoked to inspect previous sessions.")
                    }
                }
                ForEach(visible) { session in
                    Card(inset: 16) {
                        HStack(spacing: 15) {
                            if let member = state.member(session.memberId) { Avatar(member: member) }
                            VStack(alignment: .leading, spacing: 5) {
                                Text(state.member(session.memberId)?.name ?? "Member").font(.round(15, .bold))
                                Label(session.shared ? "Shared tablet" : "Personal phone",
                                      systemImage: session.shared ? "ipad.landscape" : "iphone")
                                    .font(.round(12, .medium)).foregroundStyle(Ink.slate)
                            }
                            .frame(minWidth: 120, alignment: .leading)
                            Tag(session.fromApp ? "Lookout" : "External", Ink.slate, Ink.page)
                            Spacer()
                            VStack(alignment: .leading, spacing: 4) {
                                Text("Started \(BeachTime.display(session.startedAt)) ET")
                                    .font(.round(12, .semibold))
                                HStack(spacing: 3) {
                                    Text("\(session.id.prefix(8))…\(session.id.suffix(4))").font(.mono())
                                    CopyButton(value: session.id, label: "Copy session ID")
                                }.foregroundStyle(Ink.slate)
                            }
                            Spacer()
                            if session.revokedAt == nil {
                                Button("Revoke…") {
                                    let who = state.member(session.memberId)?.name ?? "this member"
                                    model.confirmation = Confirmation(title: "Revoke this \(session.shared ? "tablet" : "phone") session?",
                                        message: "Only this session for \(who) will lose access. Its next request will return 401. Lookout signs in again on the next action.",
                                        button: "Revoke", command: Command(.revoke, id: session.id))
                                }.buttonStyle(.coast(.danger, compact: true)).disabled(model.busy)
                            } else {
                                Tag("Revoked", Ink.red, Color(hex: 0xFDECE7))
                            }
                        }
                    }
                }
                Text("Lookout reuses one session per member and device type. External sessions come from other clients, including Postman and Scalar. Proofs are never shown.")
                    .font(.round(12, .medium)).foregroundStyle(Ink.slate).lineSpacing(3).padding(.top, 4)
            }
            .padding(26)
        }
    }
}
