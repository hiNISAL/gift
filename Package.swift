// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "Gift",
    platforms: [.macOS(.v13)],
    products: [
        .executable(name: "Gift", targets: ["Gift"]),
        .executable(name: "gift-cli", targets: ["GiftCLI"])
    ],
    targets: [
        .target(name: "GiftCore", path: "src/Gift.Mac/Core"),
        .executableTarget(name: "Gift", dependencies: ["GiftCore"], path: "src/Gift.Mac/App"),
        .executableTarget(name: "GiftCLI", dependencies: ["GiftCore"], path: "src/Gift.Mac/Cli"),
        .testTarget(name: "GiftTests", dependencies: ["GiftCore", "GiftCLI", "Gift"], path: "tests/Gift.Mac.Tests")
    ]
)
