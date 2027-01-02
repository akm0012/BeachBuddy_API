import Foundation
import Testing
@testable import Lookout

@Test func requestBoundsMatchDotNetStrings() {
    #expect(!Item.valid("  \n ", quantity: 1))
    #expect(Item.valid("  " + String(repeating: "🏄", count: 25), quantity: 99))
    #expect(!Item.valid(String(repeating: "🏄", count: 25) + "x", quantity: 1))
    #expect(!Item.valid("Ice", quantity: 100))
    #expect(!Item.valid("Ice", quantity: 0))
}

@Test func commandAlwaysFitsOneLine() throws {
    let name = "Ice\n\"reset\""
    let data = try Command(.create, name: name, quantity: 2).line()
    #expect(data.last == 10)
    #expect(!data.dropLast().contains(10))
    let decoded = try #require(JSONSerialization.jsonObject(with: data) as? [String: Any])
    #expect(decoded["name"] as? String == name)
    #expect(decoded["action"] as? String == "create")
}

@Test func timesUseEasternAcrossDaylightSavingTime() {
    #expect(BeachTime.display("2026-06-01T04:00:00.1234567Z", format: "MMM d HH:mm") == "Jun 1 00:00")
    #expect(BeachTime.display("2026-12-01T04:00:00+00:00", format: "MMM d HH:mm") == "Nov 30 23:00")
    #expect(BeachTime.display("invalid") == "—")
}

@Test @MainActor func productionIsOnlyAPreview() {
    let model = LookoutModel()
    model.selectEnvironment(.prod)
    #expect(model.environment == .local)
    #expect(LookoutEnvironment.prod.baseURL == nil)
    #expect(LocalHost.address == "http://localhost:30092")
    #expect(model.notice?.text.contains("coming soon") == true)
    #expect(model.pending == nil)
    #expect(model.state == nil)
    model.stop()
}

// The opt-in check uses the built app's exact local host, .NET runtime lookup and pipe.
// It never sends anything if an existing listener prevents this sandbox from starting.
@Test(.enabled(if: ProcessInfo.processInfo.environment["LOOKOUT_TEST_APP"] == "1"))
@MainActor func bundledSandbox() async throws {
    let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        .appending(path: "../../../..").standardizedFileURL
    let bundle = try #require(Bundle(url: root.appending(path: "artifacts/Beach Buddy Lookout.app")))
    let model = LookoutModel()
    defer { model.stop() }
    model.start(in: bundle)
    try await waitFor(model) { model.state != nil }
    let initial = try #require(model.state)
    #expect(initial.members.count == 6)
    #expect(initial.board.open.count == 2)
    #expect(initial.board.completedToday.count == 1)
    #expect(model.actor == "Member 1")

    model.selectEnvironment(.prod)
    #expect(model.environment == .local)
    #expect(model.state?.traffic.isEmpty == true)
    #expect(model.notice?.text.contains("Local") == true)
    try await perform(.init(.create, name: "Beach ball", quantity: 2), on: model)
    let item = try #require(model.selected)
    #expect(item.name == "Beach ball")
    #expect(item.requester == model.actor)
    model.payload(item)
    guard case .payload(_, let text) = model.sheet else {
        Issue.record("Could not inspect the selected item")
        return
    }
    let object = try #require(JSONSerialization.jsonObject(with: Data(text.utf8)) as? [String: Any])
    #expect(object["completedAt"] is NSNull)
    #expect(object["id"] as? String == item.id)
    #expect(object["sessions"] == nil)
    model.sheet = nil
    try await perform(.init(.retry), on: model)
    #expect(model.state?.board.revision == 1)

    model.shared = true
    model.caller = 2
    try await perform(.init(.complete, id: item.id, version: item.version), on: model)
    let checked = try #require(model.selected)
    #expect(checked.id == item.id)
    #expect(checked != item)
    #expect(checked.completed)
    #expect(model.selected?.completedBy?.displayName == model.actor)
    #expect(model.state?.changes.first?.shared == true)
    #expect(model.state?.active.count == 2)
    let tablet = try #require(model.state?.active.first { $0.shared })
    try await perform(.init(.revoke, id: tablet.id), on: model)
    #expect(model.state?.active.count == 1)
    #expect(model.state?.sessions.first { $0.id == tablet.id }?.fromApp == true)
    try await perform(.init(.network, name: Network.unavailable.rawValue), on: model)
    try await perform(.init(.connect), on: model, error: true)
    try await waitFor(model) { model.state?.traffic.first?.status == 503 }
    try await perform(.init(.reset, name: Preset.empty.rawValue), on: model)
    #expect(model.state?.board.items.isEmpty == true)
    #expect(model.state?.sessions.isEmpty == true)
    #expect(model.state?.network == .normal)
    #expect(model.state?.traffic.isEmpty == true)

    // A simulated future item can sort before the result of the newest create.
    try await perform(.init(.nextDay), on: model)
    try await perform(.init(.create, name: "Tomorrow", quantity: 1), on: model)
    try await perform(.init(.realTime), on: model)
    try await perform(.init(.create, name: "Today", quantity: 1), on: model)
    #expect(model.state?.board.open.first?.name == "Tomorrow")
    #expect(model.selected?.name == "Today")
}

@MainActor private func perform(_ command: Command, on model: LookoutModel, error: Bool = false) async throws {
    model.send(command)
    try await waitFor(model) { !model.busy }
    try #require(model.notice?.error == error)
}

@MainActor private func waitFor(_ model: LookoutModel, _ ready: () -> Bool) async throws {
    let deadline = ContinuousClock.now + .seconds(35)
    while !ready(), model.problem == nil, ContinuousClock.now < deadline {
        try await Task.sleep(for: .milliseconds(30))
    }
    try #require(model.problem == nil)
    try #require(ready())
}
