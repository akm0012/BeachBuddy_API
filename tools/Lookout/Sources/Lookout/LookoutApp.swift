import SwiftUI

@main
struct LookoutApp: App {
    @NSApplicationDelegateAdaptor(Delegate.self) private var delegate
    @State private var model = LookoutModel()

    var body: some Scene {
        Window("Beach Buddy Lookout", id: "lookout") {
            LookoutWindow()
                .environment(model)
                .preferredColorScheme(.light)
                .onAppear { model.start() }
                .onDisappear { model.stop() }
                .onReceive(NotificationCenter.default.publisher(for: NSApplication.willTerminateNotification)) { _ in model.stop() }
        }
        .windowStyle(.hiddenTitleBar)
        .windowResizability(.contentMinSize)
        .defaultSize(width: 1240, height: 806)
        .defaultPosition(.center)
        .commands {
            CommandGroup(replacing: .newItem) {
                Button("New Beach List Request") { model.sheet = .compose(nil) }
                    .keyboardShortcut("n")
                    .disabled(model.busy || model.state == nil || model.sheet != nil)
            }
            CommandMenu("Sandbox") {
                ForEach(Array(Page.allCases.enumerated()), id: \.element) { i, page in
                    Button(page.rawValue) { model.page = page }
                        .keyboardShortcut(KeyEquivalent(Character(String(i + 1))))
                }
                Divider()
                Button("Refresh Snapshot") { model.send(Command(.snapshot)) }.keyboardShortcut("r")
                    .disabled(model.busy || model.state == nil)
                Button("Connect a Client") { model.sheet = .guide }.keyboardShortcut("k")
                    .disabled(model.state == nil || model.busy)
                Button("Reset Sandbox…") { model.sheet = .presets }.disabled(model.state == nil || model.busy)
            }
        }
    }
}

private final class Delegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        signal(SIGPIPE, SIG_IGN)
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
}

struct LookoutWindow: View {
    @Environment(LookoutModel.self) private var model

    var body: some View {
        @Bindable var model = model
        HStack(spacing: 0) {
            Sidebar().frame(width: 210)
            VStack(spacing: 0) {
                Banner()
                if let state = model.state {
                    VStack(spacing: 0) {
                        if state.shifted || state.network != .normal { SimulationBanner(state: state) }
                        switch model.page {
                        case .board: BoardView(state: state)
                        case .crew: CrewView(state: state)
                        case .sessions: SessionsView(state: state)
                        case .activity: ActivityView(state: state)
                        case .tools: ToolboxView(state: state)
                        }
                    }
                    .disabled(model.pending == .reset)
                    .overlay { if model.pending == .reset { ProgressView().controlSize(.large) } }
                } else {
                    StartupView()
                }
            }
            .overlay(alignment: .bottom) {
                if let notice = model.notice, model.sheet == nil {
                    NoticeView(notice: notice).padding(.bottom, 18)
                }
            }
        }
        .frame(minWidth: 1050, minHeight: 678)
        .font(.round(13, .medium))
        .foregroundStyle(Ink.navy)
        .background(Ink.page)
        .tint(Ink.teal)
        .ignoresSafeArea()
        .sheet(item: $model.sheet) { sheet in
            LookoutSheet(sheet: sheet).environment(model).preferredColorScheme(.light)
        }
        .confirmationAlert(enabled: model.sheet == nil)
    }
}

extension View {
    func confirmationAlert(enabled: Bool) -> some View {
        modifier(ConfirmAction(enabled: enabled))
    }
}

private struct ConfirmAction: ViewModifier {
    @Environment(LookoutModel.self) private var model
    let enabled: Bool
    func body(content: Content) -> some View {
        content.alert(model.confirmation?.title ?? "", isPresented: Binding(
            get: { enabled && model.confirmation != nil },
            set: { if !$0 && enabled { model.confirmation = nil } }
        ), presenting: model.confirmation) { action in
            Button("Cancel", role: .cancel) {}
            Button(action.button, role: .destructive) { model.send(action.command) }
        } message: { action in Text(action.message) }
    }
}

private struct WindowHandle: NSViewRepresentable {
    final class Handle: NSView {
        override func mouseDown(with event: NSEvent) {
            if event.clickCount == 2 { window?.zoom(nil) }
            else { window?.performDrag(with: event) }
        }
    }
    func makeNSView(context: Context) -> Handle { Handle() }
    func updateNSView(_ view: Handle, context: Context) {}
}

private struct Banner: View {
    @Environment(LookoutModel.self) private var model
    private var subtitle: String {
        guard let state = model.state else { return "Local development sandbox" }
        switch model.page {
        case .board: return "\(BeachTime.display(state.board.dayStart, format: "EEEE, MMM d"))  ·  Eastern time  ·  Revision \(state.board.revision)"
        case .crew: return "Six synthetic members  ·  Volley leaderboard"
        case .sessions: return "\(state.active.count) active  ·  \(state.sessions.count - state.active.count) revoked"
        case .activity: return "HTTP traffic and Beach List changes"
        case .tools: return "Reproduce edge cases on this Mac"
        }
    }

    var body: some View {
        ZStack(alignment: .leading) {
            Shoreline()
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 7) {
                    Image(systemName: "sun.max.fill").font(.system(size: 12)).foregroundStyle(Color(hex: 0xB95B22))
                    Overline(model.state?.preset.title ?? "Local API", color: Color(hex: 0x884B2E))
                }
                Text(model.page.rawValue).font(.round(39, .heavy)).tracking(-1.25)
                Text(subtitle).font(.round(13, .semibold)).foregroundStyle(Color(hex: 0x38555A))
            }
            .padding(.leading, 31)
            .padding(.bottom, 29)
            WindowHandle()
        }
        .frame(height: 168)
        .clipped()
    }
}

private struct SimulationBanner: View {
    @Environment(LookoutModel.self) private var model
    let state: Snapshot
    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "exclamationmark.triangle.fill")
            Text("Simulating").fontWeight(.bold)
            if state.shifted { Text(BeachTime.display(state.board.dayStart, format: "MMM d, yyyy")) }
            if state.network != .normal { Text(state.network.title) }
            Spacer()
            Button("Manage in Toolbox") { model.page = .tools }.buttonStyle(.plain).fontWeight(.bold)
        }
        .font(.round(12, .medium)).foregroundStyle(Color(hex: 0x894617))
        .padding(.horizontal, 28).frame(height: 34).background(Ink.sand)
    }
}

private struct EnvironmentSwitch: View {
    @Environment(LookoutModel.self) private var model

    var body: some View {
        HStack(spacing: 3) {
            ForEach(LookoutEnvironment.allCases) { destination in
                let active = model.environment == destination
                Button {
                    model.selectEnvironment(destination)
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: active ? "desktopcomputer" : "lock.fill")
                            .font(.system(size: 11, weight: .bold))
                        Text(destination.rawValue).font(.round(13, .bold))
                    }
                    .frame(maxWidth: .infinity, minHeight: 30)
                    .foregroundStyle(active ? Ink.navy : Color(hex: 0xBCD7D6))
                    .background(active ? Color(hex: 0xA4EEDC) : .clear, in: RoundedRectangle(cornerRadius: 8))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(destination.rawValue)
                .accessibilityAddTraits(active ? [.isSelected] : [])
                .help(active ? "Local sandbox on this Mac" : "Production access is coming soon")
            }
        }
        .padding(4)
        .background(.black.opacity(0.18), in: RoundedRectangle(cornerRadius: 11))
        .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(.white.opacity(0.11)).allowsHitTesting(false))
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Environment")
    }
}

private struct Sidebar: View {
    @Environment(LookoutModel.self) private var model
    private let soft = Color(hex: 0x9BBEBF)
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 11) {
                LifeRing().frame(width: 42, height: 42)
                VStack(alignment: .leading, spacing: 1) {
                    Overline("Beach Buddy", color: Color(hex: 0xA0D9D0))
                    Text("Lookout").font(.round(26, .heavy)).tracking(-0.6)
                }
            }
            .padding(.leading, 8).padding(.top, 44).padding(.bottom, 18)
            EnvironmentSwitch().padding(.horizontal, 3).padding(.bottom, 23)
            Overline("Workspace", color: soft).padding(.leading, 12).padding(.bottom, 11)
            ForEach(Page.allCases) { page in
                if page == .tools {
                    Overline("Developer", color: soft).padding(.leading, 12).padding(.top, 19).padding(.bottom, 11)
                }
                let badge = page == .board ? model.state?.board.open.count : nil
                RailButton(icon: page.symbol, title: page.rawValue,
                           selected: model.page == page, badge: badge) { model.page = page }
            }
            RailButton(icon: "cable.connector", title: "Connect a client") { model.sheet = .guide }
                .disabled(model.state == nil || model.pending == .reset)
            RailButton(icon: "book.pages", title: "Scalar docs", external: true) {
                if model.state != nil { NSWorkspace.shared.open(URL(string: LocalHost.address + "/docs")!) }
            }
            .disabled(model.state == nil || model.pending == .reset)
            Spacer(minLength: 12)
            VStack(alignment: .leading, spacing: 6) {
                HStack(spacing: 8) {
                    let active = model.state != nil
                    Circle().fill(active ? Color(hex: 0x61EAB1) : Ink.gold).frame(width: 8, height: 8)
                        .padding(4).background(.white.opacity(0.09), in: Circle())
                    Text(active ? "Local API online" : model.problem == nil ? "Starting…" : "API offline")
                        .font(.round(13, .bold))
                }
                HStack(spacing: 0) {
                    Text("localhost:30092").font(.mono(12)).foregroundStyle(Color(hex: 0xC1E4E0))
                    Spacer()
                    CopyButton(value: LocalHost.address, label: "Copy server URL")
                }
                Text("In memory  ·  Fakes only").font(.round(11, .medium)).foregroundStyle(soft)
            }
            .padding(14)
            .background(.white.opacity(0.066), in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(.white.opacity(0.10)))
            .padding(.bottom, 9)
            RailButton(icon: "arrow.counterclockwise", title: "Reset sandbox…") { model.sheet = .presets }
                .disabled(model.state == nil || model.busy)
        }
        .padding(.horizontal, 14)
        .padding(.bottom, 14)
        .foregroundStyle(.white)
        .background(LinearGradient(colors: [Color(hex: 0x113F4B), Color(hex: 0x0C313D)],
                                   startPoint: .topLeading, endPoint: .bottomTrailing))
    }
}

private struct RailButton: View {
    let icon: String
    let title: String
    var selected = false
    var badge: Int?
    var external = false
    var action: () -> Void
    @State private var hovering = false
    var body: some View {
        Button(action: action) {
            HStack(spacing: 10) {
                Image(systemName: icon).font(.system(size: 15, weight: .semibold))
                    .frame(width: 21).foregroundStyle(selected ? Color(hex: 0x8DF0DA) : Color(hex: 0xAAD0CD))
                Text(title).font(.round(14, selected ? .bold : .medium))
                Spacer(minLength: 0)
                if let badge { Tag("\(badge)", .white, .white.opacity(0.14)) }
                if external { Image(systemName: "arrow.up.right").font(.round(11, .bold)) }
            }
            .padding(.horizontal, 11)
            .frame(height: 41)
            .background(selected ? Color(hex: 0x206260) : .white.opacity(hovering ? 0.085 : 0),
                        in: RoundedRectangle(cornerRadius: 11))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .padding(.vertical, 2)
        .accessibilityAddTraits(selected ? [.isSelected] : [])
    }
}

private struct StartupView: View {
    @Environment(LookoutModel.self) private var model
    var body: some View {
        VStack(spacing: 17) {
            if let problem = model.problem {
                Image(systemName: "lifepreserver.fill").font(.system(size: 48)).foregroundStyle(Ink.coral)
                Text("The sandbox is offline").font(.round(23, .bold))
                Text(problem).font(.round(14, .medium)).foregroundStyle(Ink.slate)
                    .multilineTextAlignment(.center).frame(maxWidth: 390)
                Button("Try again") { model.start() }.buttonStyle(.coast(.primary))
            } else {
                ProgressView().controlSize(.large)
                Text("Setting up a fresh beach day…").font(.round(16, .semibold))
                Text("Starting the local API with six synthetic members.").foregroundStyle(Ink.slate)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
