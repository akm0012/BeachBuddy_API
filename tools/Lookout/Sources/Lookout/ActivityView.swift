import SwiftUI

struct ActivityView: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    @State private var events = false
    @State private var failures = false
    @State private var search = ""

    private var filtered: [Exchange] {
        state.traffic.filter { row in
            (!failures || row.status >= 400) && (search.isEmpty ||
                "\(row.method) \(row.path) \(row.status) \(row.fromApp ? "Lookout" : "External") \(state.member(row.memberId)?.name ?? "")"
                .localizedCaseInsensitiveContains(search))
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            HStack(spacing: 13) {
                Picker("Activity type", selection: $events) {
                    Text("HTTP (\(state.traffic.count))").tag(false)
                    Text("List events (\(state.changes.count))").tag(true)
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
                Spacer()
                if !events {
                    TextField("Route, status, member", text: $search)
                        .textFieldStyle(.roundedBorder).frame(maxWidth: 200)
                    Toggle("Errors only", isOn: $failures)
                    Button("Clear") { model.send(Command(.clear)) }
                        .buttonStyle(.coast(.secondary, compact: true)).disabled(state.traffic.isEmpty || model.busy)
                }
            }
            .frame(height: 32)
            Text(events
                 ? "One pending refresh event per real change. Delivery is disabled. Showing the latest 100."
                 : "Last 100 API calls, newest first. Times are Eastern. Headers, bodies and query strings stay private.")
                .font(.round(12, .medium)).foregroundStyle(Ink.slate)
            ScrollView {
                LazyVStack(spacing: 0) {
                    if events { changeList } else { httpList }
                }
                .background(.white, in: RoundedRectangle(cornerRadius: 16))
                .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Ink.line))
            }
            // Request sequence numbers and event revisions are independent ID spaces.
            .id(events)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .padding(26)
    }

    @ViewBuilder private var httpList: some View {
        let rows = filtered
        if rows.isEmpty {
            Island(icon: "waveform.path.ecg", title: state.traffic.isEmpty ? "Listening for requests" : "No matching requests",
                   hint: "Try a Beach List action here or send a request to localhost from another client.")
        }
        ForEach(rows) { row in
            Button { model.sheet = .exchange(row) } label: {
                HStack(spacing: 11) {
                    Text(BeachTime.display(row.at, format: "HH:mm:ss"))
                        .font(.mono(11)).foregroundStyle(Ink.slate)
                    Tag("\(row.status)", row.status >= 400 ? Ink.red : Ink.teal,
                        row.status >= 400 ? Color(hex: 0xFEEBE6) : Ink.mint)
                    Text(row.method).font(.mono(12, .bold)).frame(width: 52, alignment: .leading)
                    Text(row.path).font(.mono()).lineLimit(1).truncationMode(.middle)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Text(row.fromApp ? "Lookout" : "External").font(.round(12, .semibold))
                        .foregroundStyle(Ink.slate)
                    Text("\(row.milliseconds) ms").font(.mono(11)).frame(width: 66, alignment: .trailing)
                    Image(systemName: "chevron.right").font(.round(10, .bold)).foregroundStyle(Ink.slate)
                }
                .padding(.horizontal, 16).frame(height: 48).contentShape(Rectangle())
            }
            .buttonStyle(.plain).help(row.path)
            .overlay(alignment: .bottom) {
                if row.id != rows.last?.id { Divider().padding(.horizontal, 16) }
            }
        }
    }

    @ViewBuilder private var changeList: some View {
        if state.changes.isEmpty {
            Island(icon: "bell.badge", title: "No changes yet",
                   hint: "Seeded data has no V2 events. Add or update a request to see its revision here.")
        }
        ForEach(state.changes) { event in
            HStack(spacing: 11) {
                Tag("r\(event.revision)")
                Text(event.type).font(.mono(12, .semibold))
                Text("v\(event.itemVersion)").foregroundStyle(Ink.slate)
                Spacer()
                Label(state.member(event.actorId)?.name ?? "Member",
                      systemImage: event.shared ? "ipad.landscape" : "iphone")
                Spacer()
                Text(BeachTime.display(event.occurredAt)).font(.round(12, .medium)).foregroundStyle(Ink.slate)
                Text("\(event.itemId.prefix(8))…").font(.mono())
                CopyButton(value: event.itemId, label: "Copy request ID")
            }
            .padding(.horizontal, 16).frame(height: 51)
            .overlay(alignment: .bottom) {
                if event.id != state.changes.last?.id { Divider().padding(.horizontal, 16) }
            }
        }
    }
}
