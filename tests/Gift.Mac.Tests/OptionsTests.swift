import Foundation
import Testing
@testable import GiftCore
@testable import GiftCLI

@Test func usesDisplayLocalPointsWithNegativeOrigins() throws {
    let display = Display(id: 2, displayID: 31, bounds: CGRect(x: -1280, y: -50, width: 1280, height: 720), scale: 2)
    let options = try Options(["--duration", "2.5", "--region", "-1000,-30,640,400", "--cursor", "off",
                               "--fps", "50", "--preview", "--copy"])
    let (screen, region) = try options.resolve(in: [display])
    #expect(try screen.localRect(for: region) == CGRect(x: 280, y: 20, width: 640, height: 400))
    #expect(options.duration == 2.5 && options.fps == 50)
    #expect(!options.cursor && options.copy && options.preview)
    let full = try Options(["--monitor", "2", "--duration", "1"])
    #expect(try full.resolve(in: [display]).1 == display.bounds)
    let outside = try Options(["--duration", "1", "--region", "-50,0,100,100"])
    #expect(throws: UsageError.self) { try outside.resolve(in: [display]) }
}

@Test(arguments: [
    ["--monitor", "1"], ["--duration", "1"], ["--monitor", "0", "--duration", "2"],
    ["--monitor", "1", "--duration", "nan"], ["--region", "0,0,7,100", "--duration", "1"],
    ["--monitor", "1", "--duration", "3", "--region", "0,0,100,100"],
    ["--monitor", "1", "--duration", "3", "--fps", "51"],
    ["--monitor", "1", "--duration", "3", "--duration", "4"],
    ["--monitor", "1", "--duration", "1", "--output", "file.png"]
])
func rejectsInvalidInputBeforeCapture(args: [String]) {
    #expect(throws: UsageError.self) { try Options(args) }
}
