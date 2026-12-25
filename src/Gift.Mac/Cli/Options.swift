import Foundation
import GiftCore

struct UsageError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}

struct Options {
    var region: CGRect?
    var monitor: Int?
    let duration: Double
    var fps = 15
    var cursor = true
    var output: URL?
    var copy = false
    var preview = false

    init(_ arguments: [String]) throws {
        var args = arguments.makeIterator()
        var seen = Set<String>()
        var seconds: Double?
        while let flag = args.next() {
            guard seen.insert(flag).inserted else { throw UsageError("Duplicate option \(flag).") }
            func value() throws -> String {
                guard let value = args.next(), !value.isEmpty, !value.hasPrefix("--") else {
                    throw UsageError("Missing value for \(flag).")
                }
                return value
            }

            switch flag {
            case "--region":
                let parts = try value().split(separator: ",", omittingEmptySubsequences: false)
                let values = parts.compactMap { Int32($0.trimmingCharacters(in: .whitespaces)) }
                guard parts.count == 4, values.count == 4,
                      (8...65535).contains(values[2]), (8...65535).contains(values[3]) else {
                    throw UsageError("Expected --region x,y,width,height with dimensions of at least 8 points.")
                }
                region = CGRect(x: Int(values[0]), y: Int(values[1]), width: Int(values[2]), height: Int(values[3]))
            case "--monitor":
                guard let n = Int(try value()), n > 0 else { throw UsageError("Monitor numbers start at 1.") }
                monitor = n
            case "--duration":
                guard let n = Double(try value()), (0.1...86400).contains(n) else {
                    throw UsageError("Duration must be between 0.1 and 86400 seconds.")
                }
                seconds = n
            case "--fps":
                guard let n = Int(try value()), (1...50).contains(n) else { throw UsageError("Expected --fps 1..50.") }
                fps = n
            case "--cursor":
                switch try value() {
                case "on": cursor = true
                case "off": cursor = false
                default: throw UsageError("Expected --cursor on|off.")
                }
            case "--output":
                let url = URL(fileURLWithPath: try value()).standardizedFileURL
                guard url.pathExtension.lowercased() == "gif" else { throw UsageError("Expected --output FILE.gif.") }
                guard !FileManager.default.fileExists(atPath: url.path) else { throw UsageError("Output already exists.") }
                output = url
            case "--copy": copy = true
            case "--preview": preview = true
            default: throw UsageError("Unexpected option \(flag). See --help.")
            }
        }
        guard let seconds else { throw UsageError("record requires --duration SECONDS.") }
        duration = seconds
        guard (monitor == nil) != (region == nil) else { throw UsageError("Choose either --region or --monitor.") }
    }

    func resolve(in displays: [Display]) throws -> (Display, CGRect) {
        if let monitor, let display = displays.first(where: { $0.id == monitor }) {
            return (display, display.bounds)
        }
        if let region, let display = displays.first(where: { $0.bounds.contains(region) }) {
            return (display, region)
        }
        throw UsageError("Choose an area within one display. Run gift-cli monitors.")
    }
}
