import SwiftUI

struct CallerBar<Trailing: View>: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    @ViewBuilder var trailing: Trailing

    var body: some View {
        HStack(spacing: 12) {
            Text("Act as").font(.round(13, .semibold)).foregroundStyle(Ink.slate)
            Menu {
                ForEach(state.members.sorted { $0.name < $1.name }) { member in
                    Button {
                        model.caller = member.number
                    } label: {
                        if member.number == model.caller {
                            Label("\(member.name)  ·  \(member.alias)", systemImage: "checkmark")
                        } else {
                            Text("\(member.name)  ·  \(member.alias)")
                        }
                    }
                }
            } label: {
                HStack(spacing: 7) {
                    if let member = state.caller(model.caller) { Avatar(member: member, size: 25) }
                    Text(model.actor).font(.round(13, .bold)).foregroundStyle(Ink.navy)
                }
            }
            .menuStyle(.borderlessButton).menuIndicator(.visible).fixedSize()
            .padding(.horizontal, 10).frame(height: 37)
            .background(.white, in: RoundedRectangle(cornerRadius: 11))
            .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(Ink.line).allowsHitTesting(false))
            .help("Change the synthetic caller for the next request")
            HStack(spacing: 1) {
                ForEach([false, true], id: \.self) { tablet in
                    let active = tablet == model.shared
                    Button {
                        model.shared = tablet
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: tablet ? "ipad.landscape" : "iphone")
                            Text(tablet ? "Tablet" : "Phone")
                        }
                        .font(.round(12, .bold))
                        .foregroundStyle(active ? Ink.teal : Ink.slate)
                        .padding(.horizontal, 11).frame(height: 31)
                        .background(active ? .white : .clear, in: RoundedRectangle(cornerRadius: 8))
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(active ? [.isSelected] : [])
                    .help(tablet ? "Act through a shared tablet session" : "Act through a personal phone session")
                }
            }
            .padding(3)
            .background(Color(hex: 0xE4EDEB), in: RoundedRectangle(cornerRadius: 11))
            Spacer(minLength: 0)
            if model.busy { ProgressView().controlSize(.small) }
            trailing
        }
        .disabled(model.busy)
        .padding(.horizontal, 28).padding(.vertical, 17)
        .background(.white.opacity(0.63))
        .overlay(alignment: .bottom) { Rectangle().fill(Ink.line).frame(height: 1) }
    }
}

struct BoardView: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    var body: some View {
        CallerBar(state: state) {
            Button { model.payload() } label: { Label("Board JSON", systemImage: "curlybraces") }
                .buttonStyle(.coast())
            Button { model.sheet = .compose(nil) } label: {
                Label("New request", systemImage: "plus")
            }
            .buttonStyle(.coast(.primary)).help("Create a request (⌘N)")
        }
        HStack(alignment: .top, spacing: 0) {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 11) {
                    SectionTitle("Open requests", state.board.open.count)
                        .padding(.bottom, 3)
                    if state.board.open.isEmpty {
                        Island(icon: "sun.max.fill", title: "All caught up",
                               hint: "Add a request here or send one from a connected client.")
                    }
                    // An ID can move between these two groups, or be reseeded by a reset.
                    // Rebuild the visible row for a changed snapshot, retaining selection by API ID.
                    ForEach(state.board.open, id: \.self) { item in
                        RequestRow(item: item, selected: model.selected?.id == item.id)
                    }
                    SectionTitle("Completed today", state.board.completedToday.count)
                        .padding(.top, 15).padding(.bottom, 3)
                    if state.board.completedToday.isEmpty {
                        Text("Check off an open request to see it here until Eastern midnight.")
                            .font(.round(13)).foregroundStyle(Ink.slate)
                    }
                    ForEach(state.board.completedToday, id: \.self) { item in
                        RequestRow(item: item, selected: model.selected?.id == item.id)
                    }
                }
                .padding(.leading, 28).padding(.trailing, 18).padding(.vertical, 23)
            }
            ScrollView {
                if let item = model.selected {
                    Inspector(item: item).padding(.top, 23)
                } else {
                    Island(icon: "cursorarrow.click.2", title: "Item inspector",
                           hint: "Select a request to see its version, attribution and JSON.")
                        .padding(.top, 23)
                }
                HStack {
                    Image(systemName: "arrow.triangle.2.circlepath")
                    Text("Updates automatically from the local API")
                }
                .font(.round(11, .medium)).foregroundStyle(Ink.slate).padding(.bottom, 20).padding(.top, 5)
            }
            .frame(width: 318)
            .padding(.trailing, 28)
        }
        .frame(maxHeight: .infinity)
    }
}

private struct ItemIcon: View {
    let name: String

    private var style: (String, UInt32, UInt32) {
        let text = name.lowercased()
        if text.contains("ice") { return ("snowflake", 0x247FA4, 0xE0F3FC) }
        if text.contains("towel") { return ("water.waves", 0x117C79, 0xD7F4E8) }
        if text.contains("chair") { return ("chair.lounge.fill", 0xAC631A, 0xFFF0D1) }
        if text.contains("watermelon") { return ("leaf.fill", 0x237544, 0xD7F4E8) }
        if text.contains("water") { return ("waterbottle.fill", 0x247FA4, 0xE0F3FC) }
        if text.contains("ball") { return ("volleyball.fill", 0xAC631A, 0xFFF0D1) }
        if text.contains("umbrella") { return ("beach.umbrella.fill", 0xBC4933, 0xFEE4DB) }
        if text.contains("glass") { return ("sunglasses.fill", 0x6953A6, 0xEFE8FA) }
        if text.contains("sun") { return ("sun.max.fill", 0xAC631A, 0xFFF0D1) }
        if text.contains("cooler") { return ("refrigerator.fill", 0x247FA4, 0xE0F3FC) }
        return ("bag.fill", 0xBC4933, 0xFEE4DB)
    }

    var body: some View {
        let (icon, tint, fill) = style
        Image(systemName: icon).font(.system(size: 22, weight: .semibold))
            .foregroundStyle(Color(hex: tint)).frame(width: 47, height: 47)
            .background(Color(hex: fill), in: RoundedRectangle(cornerRadius: 14))
            .accessibilityHidden(true)
    }
}

private struct RequestRow: View {
    @Environment(LookoutModel.self) private var model
    let item: Item
    let selected: Bool
    @State private var hovering = false
    var body: some View {
        HStack(spacing: 8) {
            Button {
                model.selectedID = item.id
            } label: {
                HStack(spacing: 13) {
                    ItemIcon(name: item.name)
                    VStack(alignment: .leading, spacing: 5) {
                        HStack(spacing: 8) {
                            Text(item.name).font(.round(16, .bold)).lineLimit(1)
                            Tag("×\(item.quantity)", Ink.slate, Ink.page)
                        }
                        Text(item.completed ? "Checked off by \(item.completer)" : "Requested by \(item.requester)")
                            .font(.round(12, .medium)).foregroundStyle(Ink.slate).lineLimit(1)
                    }
                    Spacer(minLength: 0)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain).help("Inspect \(item.name)")
            .accessibilityAddTraits(selected ? [.isSelected] : [])
            if item.completed {
                Image(systemName: "checkmark.circle.fill").font(.system(size: 24))
                    .foregroundStyle(Ink.teal).frame(width: 36, height: 36)
            } else {
                Button { model.send(Command(.complete, id: item.id, version: item.version)) } label: {
                    Image(systemName: hovering ? "checkmark.circle" : "circle").font(.system(size: 24))
                        .foregroundStyle(hovering ? Ink.teal : Color(hex: 0x8DAAA8))
                        .frame(width: 36, height: 36).contentShape(Circle())
                }
                .buttonStyle(.plain).help("Mark \(item.name) complete as \(model.actor)")
                .accessibilityLabel("Complete \(item.name)")
                .accessibilityRemoveTraits(.isSelected)
                .disabled(model.busy)
            }
        }
        .padding(.leading, 15).padding(.trailing, 13).padding(.vertical, 15)
        .background(selected ? Color(hex: 0xF5FFFB) : .white, in: RoundedRectangle(cornerRadius: 16))
        .overlay {
            RoundedRectangle(cornerRadius: 16)
                .strokeBorder(selected ? Ink.teal : hovering ? Ink.aqua : Ink.line, lineWidth: selected ? 1.8 : 1)
                .allowsHitTesting(false)
        }
        .onHover { hovering = $0 }
    }
}

private struct Inspector: View {
    @Environment(LookoutModel.self) private var model
    let item: Item
    var body: some View {
        Card {
            HStack {
                Overline("Item inspector")
                Spacer()
                Button { model.payload(item) } label: {
                    Label("JSON", systemImage: "curlybraces").font(.round(12, .bold))
                }.buttonStyle(.plain).foregroundStyle(Ink.teal).help("View the item payload")
            }
            HStack(alignment: .top, spacing: 8) {
                Text(item.name).font(.round(22, .heavy)).lineLimit(3).textSelection(.enabled)
                Spacer(minLength: 0)
                Tag(item.completed ? "Complete" : "Open", item.completed ? Ink.teal : Color(hex: 0x93570B),
                    item.completed ? Ink.mint : Ink.sand)
                    .padding(.top, 3)
            }
            Divider()
            VStack(spacing: 9) {
                InfoLine(label: "Quantity", value: "\(item.quantity)")
                InfoLine(label: "Requested by", value: item.requester)
                InfoLine(label: "Created", value: BeachTime.display(item.createdAt))
                if let completed = item.completedAt {
                    InfoLine(label: "Completed by", value: item.completer)
                    InfoLine(label: "Completed", value: BeachTime.display(completed))
                }
                InfoLine(label: "Version", value: "v\(item.version)")
                InfoLine(label: "Request ID", value: item.id, copy: true)
            }
            Divider()
            if item.completed {
                Label("Completed requests are locked.", systemImage: "lock.fill")
                    .font(.round(12, .semibold)).foregroundStyle(Ink.slate)
            } else {
                VStack(spacing: 9) {
                    Button { model.send(Command(.complete, id: item.id, version: item.version)) } label: {
                        Label("Mark complete", systemImage: "checkmark").frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.coast(.primary))
                    HStack(spacing: 9) {
                        Button { model.sheet = .compose(item) } label: {
                            Label("Edit", systemImage: "pencil").frame(maxWidth: .infinity)
                        }.buttonStyle(.coast())
                        Button {
                            model.confirmation = Confirmation(title: "Remove \(item.name)?",
                                message: "It will disappear from the list for every connected client.",
                                button: "Remove", command: Command(.remove, id: item.id, version: item.version))
                        } label: {
                            Label("Remove", systemImage: "trash").frame(maxWidth: .infinity)
                        }.buttonStyle(.coast(.danger))
                    }
                }
                .disabled(model.busy)
            }
        }
    }
}
