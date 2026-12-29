import Foundation

// There is deliberately no URL, shell, database setting or executable picker.
// Only the copy of BeachBuddy.Local packaged alongside this app can own the sandbox.
@MainActor
final class LocalHost {
    enum Failure: Error { case missingRuntime, missingBundle, disconnected }
    static let address = LookoutEnvironment.local.baseURL!.absoluteString
    private var process: Process?
    private var input: FileHandle?
    private var reader: Task<Void, Never>?

    static func dotnet() throws -> URL {
        let files = FileManager.default
        let home = files.homeDirectoryForCurrentUser
        let candidates = [
            home.appending(path: ".dotnet/beachbuddy-10/dotnet"),
            home.appending(path: ".dotnet/dotnet"),
            URL(filePath: "/usr/local/share/dotnet/dotnet"),
            URL(filePath: "/opt/homebrew/opt/dotnet/libexec/dotnet"),
            URL(filePath: "/usr/local/opt/dotnet/libexec/dotnet")
        ]
        guard let executable = candidates.first(where: { url in
            guard files.isExecutableFile(atPath: url.path) else { return false }
            let shared = url.deletingLastPathComponent().appending(path: "shared/Microsoft.AspNetCore.App")
            return (try? files.contentsOfDirectory(atPath: shared.path).contains { $0.hasPrefix("10.") }) == true
        }) else { throw Failure.missingRuntime }
        return executable
    }

    func start(in bundle: Bundle, receive: @escaping @MainActor @Sendable (Data?) -> Void) throws {
        guard let server = bundle.resourceURL?.appending(path: "Local/BeachBuddy.Local.dll"),
              FileManager.default.fileExists(atPath: server.path) else { throw Failure.missingBundle }
        let executable = try Self.dotnet()
        let host = Process()
        host.executableURL = executable
        host.arguments = [server.path, "--lookout"]
        host.currentDirectoryURL = server.deletingLastPathComponent()
        host.environment = [
            "HOME": FileManager.default.homeDirectoryForCurrentUser.path,
            "DOTNET_ROOT": executable.deletingLastPathComponent().path,
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_NOLOGO": "1",
            "LANG": "en_US.UTF-8"
        ]
        let toServer = Pipe()
        let fromServer = Pipe()
        host.standardInput = toServer
        host.standardOutput = fromServer
        host.standardError = FileHandle.nullDevice
        try host.run()
        process = host
        input = toServer.fileHandleForWriting
        let stream = fromServer.fileHandleForReading
        reader = Task.detached(priority: .userInitiated) {
            do {
                for try await line in stream.bytes.lines {
                    guard !Task.isCancelled else { return }
                    await receive(Data(line.utf8))
                }
            } catch { /* Report a closed pipe without including process output. */ }
            if !Task.isCancelled { await receive(nil) }
        }
    }

    func send(_ command: Command) throws {
        guard let input, process?.isRunning == true else { throw Failure.disconnected }
        try input.write(contentsOf: command.line())
    }

    func stop() {
        reader?.cancel()
        reader = nil
        try? input?.close()
        input = nil
        if let child = process {
            // EOF normally disposes Kestrel. A timeout may stop only our own stuck child.
            Task {
                try? await Task.sleep(for: .seconds(3))
                if child.isRunning { child.terminate() }
            }
        }
        process = nil
    }
}
