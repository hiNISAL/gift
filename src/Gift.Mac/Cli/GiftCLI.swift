import AppKit
import GiftCore

@main
struct GiftCLI {
    static let help = """
    Gift | macOS GIF recorder
    gift-cli monitors [--json]
    gift-cli record (--region X,Y,W,H | --monitor N) --duration SECONDS
                    [--output FILE.gif] [--copy] [--preview] [--fps 1..50] [--cursor on|off] [--json]

    Regions use screen points from the top left of the primary display and must fit one display.
    Default: 15 fps with cursor. Without --output, the GIF is temporary. Existing files are never replaced.
    """

    @MainActor static func main() async {
        let json = CommandLine.arguments.contains("--json")
        let args = CommandLine.arguments.dropFirst().filter { $0 != "--json" }

        func printJSON(_ value: some Encodable) throws {
            print(String(decoding: try JSONEncoder().encode(value), as: UTF8.self))
        }
        do {
            switch args.first {
            case nil, "--help", "-h", "help": print(help)
            case "monitors":
                guard args.count == 1 else { throw UsageError("monitors takes no arguments.") }
                let displays = Display.all
                if json { try printJSON(displays) }
                else {
                    for display in displays {
                        let r = display.bounds
                        print("\(display.id): \(Int(r.minX)),\(Int(r.minY)),\(Int(r.width)),\(Int(r.height)) (\(display.scale)×)")
                    }
                }
            case "record":
                let options = try Options(Array(args.dropFirst()))
                let (display, region) = try options.resolve(in: Display.all)
                guard let result = try await ScreenRecorder().run(
                    display: display, region: region, fps: options.fps,
                    cursor: options.cursor, duration: options.duration
                ) else { throw CancellationError() }
                let saved = try options.output.map { try result.save(to: $0) } ?? result
                if options.output != nil { try? FileManager.default.removeItem(at: result.url) }
                if options.copy { try saved.copy() }
                if options.preview { NSWorkspace.shared.open(saved.url) }
                if json { try printJSON(saved) }
                else { print(saved.path) }
            default: throw UsageError("Unknown command. See gift-cli --help.")
            }
        } catch {
            let code: Int32 = error is UsageError ? 2 : 1
            if json {
                struct Failure: Encodable { let ok = false; let error: String; let exitCode: Int32 }
                try? printJSON(Failure(error: error.localizedDescription, exitCode: code))
            } else {
                FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8))
            }
            exit(code)
        }
    }
}
