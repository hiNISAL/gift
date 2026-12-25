import SwiftUI
import Testing
@testable import GiftCore
@testable import Gift

private let resources = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
    .deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("src/Gift")

@Test(arguments: Strings.languages)
func sharesWindowsTranslations(tag: String) {
    let strings = Strings(language: tag, resources: resources)
    for key in ["ChooseArea", "Tagline", "SelectHint", "Copy", "Save", "RecordingError",
                "ShortcutEdit", "ShortcutPress", "ShortcutReset", "ShortcutInput", "ShortcutInvalid", "ShortcutConflict"] {
        #expect(strings(key) != key)
    }
    if tag == "zh-Hant" { #expect(strings("ChooseArea") == "選取錄製範圍") }
}

@Test @MainActor func mainAndPreviewWindowsFitTheirContent() throws {
    _ = NSApplication.shared
    let app = GiftApp(strings: Strings(language: "zh-Hant", resources: resources))
    let window = app.makeWindow()
    #expect(window.frame.width == 360)
    #expect((170...225).contains(window.frame.height))

    let context = try #require(CGContext(data: nil, width: 640, height: 360, bitsPerComponent: 8, bytesPerRow: 0,
                                         space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue))
    let writer = try GIFWriter()
    for i in 0..<3 {
        context.setFillColor(red: CGFloat(i) / 3, green: 0.3, blue: 0.2, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: 640, height: 360))
        writer.append(try #require(context.makeImage()), at: Double(i))
    }
    let recording = try writer.finish(at: 3)
    defer { try? FileManager.default.removeItem(at: recording.url) }
    let preview = GiftApp(strings: app.strings, result: recording).makeWindow()
    #expect(preview.frame.width >= 560)
    #expect(preview.frame.height >= 400)
}
