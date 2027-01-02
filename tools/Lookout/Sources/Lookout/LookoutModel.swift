import AppKit
import Observation

enum Page: String, Identifiable, CaseIterable {
    case board = "Beach List", crew = "Crew & scores", sessions = "Sessions", activity = "Activity", tools = "Toolbox"
    var id: Self { self }
    var symbol: String {
        switch self {
        case .board: "checklist"
        case .crew: "person.3.fill"
        case .sessions: "iphone.and.arrow.forward"
        case .activity: "waveform.path.ecg"
        case .tools: "slider.horizontal.3"
        }
    }
}

enum Sheet: Identifiable {
    case compose(Item?), payload(String, String), score(Member), guide, exchange(Exchange), presets
    var id: String {
        switch self {
        case .compose: "compose"
        case .payload: "payload"
        case .score: "score"
        case .guide: "guide"
        case .exchange: "exchange"
        case .presets: "presets"
        }
    }
}

struct Confirmation: Identifiable {
    let title: String
    let message: String
    let button: String
    let command: Command
    var id: String { title }
}

struct Notice {
    let text: String
    var error = false
    var symbol = "checkmark.circle.fill"
}

@MainActor @Observable
final class LookoutModel {
    // Local administration belongs exclusively to the bundled process. Prod is a preview only.
    let environment = LookoutEnvironment.local
    var page = Page.board
    var sheet: Sheet?
    var confirmation: Confirmation?
    var notice: Notice?
    var selectedID: String?
    var caller = 6 // The shared fixture numbers the aliases independently of the display names.
    var shared = false
    private(set) var state: Snapshot?
    private(set) var problem: String?
    private(set) var pending: Action?
    @ObservationIgnored private var host: LocalHost?
    @ObservationIgnored private var lastReply = Data()
    @ObservationIgnored private var poll: Task<Void, Never>?
    @ObservationIgnored private var timeout: Task<Void, Never>?
    @ObservationIgnored private var dismissal: Task<Void, Never>?
    @ObservationIgnored private var polling = false

    var busy: Bool { pending != nil }
    var selected: Item? { state?.board.selected(selectedID) }
    var actor: String { state?.caller(caller)?.name ?? "Member" }
    var device: String { shared ? "Tablet" : "Phone" }

    func selectEnvironment(_ destination: LookoutEnvironment) {
        guard destination != environment else { return }
        show("Prod is coming soon. You’re still on Local.", symbol: "info.circle.fill")
    }

    func start(in bundle: Bundle = .main) {
        stop()
        problem = nil
        let child = LocalHost()
        host = child
        do {
            try child.start(in: bundle) { [weak self, weak child] data in
                guard let self, let child, self.host === child else { return }
                self.received(data)
            }
            watch()
            poll = Task { [weak self] in
                while !Task.isCancelled {
                    try? await Task.sleep(for: .milliseconds(850))
                    guard !Task.isCancelled, let self else { return }
                    if !self.busy && !self.polling && self.state != nil { self.send(Command(.poll)) }
                }
            }
        } catch LocalHost.Failure.missingRuntime {
            fail("Install the .NET 10 SDK for this Mac, then try again. Lookout needs the ASP.NET Core 10 runtime.")
        } catch {
            fail("The local host is missing or could not start. Rebuild the app with ./run-lookout.sh in the API checkout.")
        }
    }

    func stop() {
        poll?.cancel()
        timeout?.cancel()
        dismissal?.cancel()
        host?.stop()
        host = nil
        lastReply = Data()
        state = nil
        notice = nil
        pending = nil
        polling = false
        sheet = nil
        confirmation = nil
    }

    private func fail(_ message: String) {
        stop()
        problem = message
    }

    private func watch() {
        timeout?.cancel()
        timeout = Task { [weak self] in
            try? await Task.sleep(for: .seconds(30), clock: .suspending)
            if !Task.isCancelled { self?.fail("The sandbox stopped responding. Restart with a fresh beach day.") }
        }
    }

    func send(_ input: Command) {
        guard let host, !busy else { return }
        var command = input
        command.member = caller
        command.shared = shared
        if command.action == .poll {
            polling = true
        } else {
            pending = command.action
            notice = nil
        }
        do {
            try host.send(command)
            watch()
        } catch {
            fail("Lost contact with this sandbox. Start again to reset the local data.")
        }
    }

    private func received(_ data: Data?) {
        guard let data, let reply = try? JSONDecoder().decode(Reply.self, from: data) else {
            fail("The local server stopped unexpectedly. Restart with a fresh beach day.")
            return
        }
        if let error = reply.error {
            fail(error == "unavailable"
                ? "Port 30092 is busy. Stop the other local server, then try again. Lookout left it untouched."
                : "Couldn’t start the local API. Rebuild the app with ./run-lookout.sh, then try again.")
            return
        }
        if let snapshot = reply.state {
            state = snapshot
            lastReply = data
            selectedID = snapshot.board.selected(selectedID)?.id
        } else if reply.unchanged != true {
            fail("Unrecognized reply. Rebuild the app with its matching local server.")
            return
        }
        // A manual action can be queued just after an idle poll. The pipe is ordered.
        if polling {
            polling = false
            if pending == nil { timeout?.cancel() }
            return
        }
        timeout?.cancel()
        guard let action = pending else { return }
        pending = nil
        if let status = reply.status, status >= 400 {
            show(Self.errorMessage(status), error: true)
            return
        }
        if [.create, .edit, .score, .reset].contains(action) { sheet = nil }
        if action == .create { selectedID = state?.lastCreatedId }
        if action == .reset {
            selectedID = state?.board.items.first?.id
            page = .board
        }
        let message: String? = switch action {
        case .create: "Added to the Beach List"
        case .edit: "Request updated"
        case .complete: "Checked off!"
        case .remove: "Request removed"
        case .retry: "Replayed the last create with its original key"
        case .score: "Volley score saved"
        case .revoke: "Session revoked"
        case .connect: "\(actor) connected as \(device.lowercased())"
        case .reset: "Fresh sandbox ready"
        case .nextDay: "Advanced past Eastern midnight"
        case .realTime: "Restored the real beach date"
        case .network: state?.network.title
        case .clear: "HTTP activity cleared"
        case .snapshot: "Snapshot refreshed"
        case .poll: nil
        }
        if let message { show(message) }
    }

    static func errorMessage(_ status: Int) -> String {
        switch status {
        case 400: "400 · Check the name and quantity."
        case 401: "401 · Session ended. Connect again."
        case 403: "403 · This caller does not have access."
        case 404: "404 · This item or session is no longer available."
        case 409: "409 · The request is locked or the retry conflicts."
        case 412: "412 · Another client changed this item. Reopen it to use the latest version."
        case 429: "429 · Too many sign-ins. Wait a moment before trying again."
        case 503: "503 · V2 unavailable. Check the network setting in Toolbox."
        default: "HTTP \(status) · Check Activity for details."
        }
    }

    func reset(_ preset: Preset) {
        confirmation = Confirmation(title: "Load \(preset.title)?",
            message: "This replaces all requests, sessions, scores and activity in this sandbox. Connected clients will need to sign in again.",
            button: "Reset sandbox", command: Command(.reset, name: preset.rawValue))
    }

    func payload(_ item: Item? = nil) {
        do {
            let json = try Payload.board(from: lastReply, item: item?.id)
            sheet = .payload(item?.name ?? "Beach List board", json)
        } catch { show("Refresh the board and try again.", error: true) }
    }

    func copy(_ text: String, _ label: String = "Copied") {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        show(label)
    }

    func show(_ text: String, error: Bool = false, symbol: String = "checkmark.circle.fill") {
        dismissal?.cancel()
        notice = Notice(text: text, error: error, symbol: symbol)
        dismissal = Task { [weak self] in
            try? await Task.sleep(for: .seconds(error ? 7 : 3))
            if !Task.isCancelled { self?.notice = nil }
        }
    }
}
