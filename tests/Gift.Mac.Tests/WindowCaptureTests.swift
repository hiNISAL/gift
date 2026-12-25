import AppKit
import ImageIO
@preconcurrency import ScreenCaptureKit
import Testing
@testable import GiftCore
@testable import Gift

// Opt in on a logged-in Mac. Only the test process's generated window is eligible.
@Test(.enabled(if: ProcessInfo.processInfo.environment["GIFT_TEST_WINDOW"] == "1"))
@MainActor func recordsOnlyTheTestWindow() async throws {
    guard #available(macOS 14.4, *) else { return }
    _ = NSApplication.shared
    let window = NSWindow(contentRect: CGRect(x: 50, y: 50, width: 160, height: 90),
                          styleMask: .borderless, backing: .buffered, defer: false)
    window.backgroundColor = .red
    window.hasShadow = false
    window.orderFrontRegardless()
    defer { window.orderOut(nil) }
    window.display()

    // Use a small simulated display around our test window. Its center is the
    // recording region, with room for the controls below it.
    let screen = window.frame.insetBy(dx: -60, dy: -60)
    let region = CGRect(origin: CGPoint(x: 60, y: 60), size: window.frame.size)
    let controls = RecordingControls(app: GiftApp(), screenFrame: screen, workArea: screen, region: region)
    controls.show()
    defer { controls.hide() }
    let mask = try #require(controls.mask)
    #expect(mask.isVisible && controls.toolbar.isVisible)
    #expect(controls.toolbar.level.rawValue > mask.level.rawValue)
    #expect(!controls.toolbar.frame.intersects(window.frame))

    let content = try await SCShareableContent.currentProcess
    let target = try #require(content.windows.first { $0.windowID == window.windowNumber })
    let filter = SCContentFilter(desktopIndependentWindow: target)
    let config = ScreenRecorder.configuration(size: window.frame.size, fps: 15, cursor: false)

    // Continue changing the content well past the stream's four-buffer capacity.
    // Blue must only appear near the end, so a frozen first few frames cannot pass.
    var animation: Task<Void, Never>?
    defer { animation?.cancel() }
    let recording = try await ScreenRecorder().capture(filter: filter, config: config, duration: 2) {
        animation = Task { @MainActor in
            for i in 1...15 {
                do { try await Task.sleep(for: .milliseconds(100)) }
                catch { return }
                window.backgroundColor = i == 15 ? .blue : (i.isMultiple(of: 2) ? .red : .green)
                window.display()
            }
        }
    }
    controls.hide()
    #expect(!mask.isVisible && !controls.toolbar.isVisible)
    let result = try #require(recording)
    defer { try? FileManager.default.removeItem(at: result.url) }
    let source = try #require(CGImageSourceCreateWithURL(result.url as CFURL, nil))
    #expect(result.width == 160 && result.height == 90)
    #expect(CGImageSourceGetCount(source) > 10)
    #expect(abs(result.durationSeconds - 2) < 0.3)
    #expect(try decodedPixel(source, CGImageSourceGetCount(source) - 1)[2] > 200)

    // Verify that ScreenCaptureKit delivered the changes, not duplicate or blank buffers.
    var channels = Set<Int>()
    for index in 0..<CGImageSourceGetCount(source) {
        let rgb = try decodedPixel(source, index)
        for channel in 0..<3 where rgb[channel] > 200 && rgb[(channel + 1) % 3] < 100 {
            channels.insert(channel)
        }
    }
    #expect(channels == [0, 1, 2])
}
