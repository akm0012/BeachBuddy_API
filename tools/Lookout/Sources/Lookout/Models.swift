import Foundation

enum LookoutEnvironment: String, CaseIterable, Identifiable {
    case local = "Local"
    case prod = "Prod"

    var id: Self { self }
    var baseURL: URL? {
        switch self {
        case .local: URL(string: "http://localhost:30092")
        case .prod: nil
        }
    }
}

enum Preset: String, CaseIterable, Identifiable, Codable {
    case standard, busy, empty
    var id: Self { self }
    var title: String {
        switch self {
        case .standard: "Beach day"
        case .busy: "High tide"
        case .empty: "Clean slate"
        }
    }
    var detail: String {
        switch self {
        case .standard: "2 open, 1 completed. Matches Postman."
        case .busy: "7 open, 3 completed. Duplicates and a quantity of 99."
        case .empty: "No requests. Six members and scores stay seeded."
        }
    }
    var symbol: String {
        switch self {
        case .standard: "beach.umbrella.fill"
        case .busy: "water.waves"
        case .empty: "sparkles"
        }
    }
}

enum Network: String, CaseIterable, Identifiable, Codable {
    case normal, slow, unavailable
    var id: Self { self }
    var title: String {
        switch self {
        case .normal: "Normal"
        case .slow: "Slow · +1.2s"
        case .unavailable: "Outage · 503"
        }
    }
}

struct Member: Decodable, Identifiable, Equatable {
    let id: String
    let name: String
    let number: Int
    let scoreId: String
    let wins: Int
    var alias: String { "local-\(number)" }
}

struct Attribution: Decodable, Hashable {
    let id: String
    let displayName: String
    let photoUrl: String?
}

struct Item: Identifiable, Decodable, Hashable {
    let id: String
    let name: String
    let quantity: Int
    let requestedBy: Attribution?
    let createdAt: String
    let completedAt: String?
    let completedBy: Attribution?
    let version: Int
    var completed: Bool { completedAt != nil }
    var requester: String { requestedBy?.displayName ?? "Unknown member" }
    var completer: String { completedBy?.displayName ?? "Legacy client" }

    static func valid(_ name: String, quantity: Int) -> Bool {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        return (1...50).contains(trimmed.utf16.count) && (1...99).contains(quantity)
    }
}

struct Board: Decodable {
    let revision: Int
    let dayStart: String
    let dayEnd: String
    let open: [Item]
    let completedToday: [Item]
    var items: [Item] { open + completedToday }
    func selected(_ id: String?) -> Item? { items.first { $0.id == id } ?? open.first ?? completedToday.first }
}

struct Session: Identifiable, Decodable {
    let id: String
    let memberId: String
    let shared: Bool
    let startedAt: String
    let revokedAt: String?
    let fromApp: Bool
}

struct Exchange: Identifiable, Decodable {
    let id: Int
    let at: String
    let method: String
    let path: String
    let status: Int
    let milliseconds: Int
    let fromApp: Bool
    let memberId: String?
    let shared: Bool?
    let notification: String?
}

struct Change: Identifiable, Decodable {
    var id: Int { revision }
    let revision: Int
    let type: String
    let itemId: String
    let itemVersion: Int
    let actorId: String
    let shared: Bool
    let occurredAt: String
}

struct Snapshot: Decodable {
    let board: Board
    let members: [Member]
    let sessions: [Session]
    let changes: [Change]
    let notifications: Int
    let receipts: Int
    let removed: Int
    let traffic: [Exchange]
    let network: Network
    let shifted: Bool
    let preset: Preset
    let lastCreate: String?
    let lastCreatedId: String?

    var active: [Session] { sessions.filter { $0.revokedAt == nil } }
    func member(_ id: String?) -> Member? { members.first { $0.id == id } }
    func caller(_ number: Int) -> Member? { members.first { $0.number == number } }
}

enum Action: String, Encodable {
    case poll, snapshot, connect, create, edit, remove, complete, retry, score, revoke, network
    case reset, clear, nextDay, realTime
}

struct Command: Encodable {
    let action: Action
    var id: String?
    var member: Int?
    var shared: Bool?
    var name: String?
    var quantity: Int?
    var version: Int?

    init(_ action: Action, id: String? = nil, name: String? = nil, quantity: Int? = nil, version: Int? = nil) {
        self.action = action
        self.id = id
        self.name = name
        self.quantity = quantity
        self.version = version
    }

    func line() throws -> Data { try JSONEncoder().encode(self) + Data([0x0a]) }
}

struct Reply: Decodable {
    let state: Snapshot?
    let unchanged: Bool?
    let status: Int?
    let error: String?
}

// Keep the API's original null fields and timestamp precision in the JSON inspector.
enum Payload {
    static func board(from reply: Data, item: String? = nil) throws -> String {
        let root = try JSONSerialization.jsonObject(with: reply) as? [String: Any]
        let state = root?["state"] as? [String: Any]
        guard let board = state?["board"] as? [String: Any] else { throw CocoaError(.coderReadCorrupt) }
        var value = board
        if let item {
            let rows = ["open", "completedToday"].flatMap { board[$0] as? [[String: Any]] ?? [] }
            guard let row = rows.first(where: { $0["id"] as? String == item }) else {
                throw CocoaError(.coderValueNotFound)
            }
            value = row
        }
        let data = try JSONSerialization.data(withJSONObject: value, options: [.prettyPrinted, .withoutEscapingSlashes, .sortedKeys])
        return String(decoding: data, as: UTF8.self)
    }
}

enum BeachTime {
    static let zone = TimeZone(identifier: "America/New_York")!

    static func parse(_ value: String) -> Date? {
        (try? Date(value, strategy: .iso8601.time(includingFractionalSeconds: true)))
            ?? (try? Date(value, strategy: .iso8601))
    }

    static func display(_ value: String, format: String = "MMM d, h:mm a") -> String {
        guard let date = parse(value) else { return "—" }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = zone
        formatter.dateFormat = format
        return formatter.string(from: date)
    }
}
