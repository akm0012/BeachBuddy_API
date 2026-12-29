// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "Lookout",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "Lookout"),
        .testTarget(name: "LookoutTests", dependencies: ["Lookout"])
    ]
)
