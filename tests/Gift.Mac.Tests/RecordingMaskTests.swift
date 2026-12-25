import AppKit
import Testing
@testable import Gift

@Test @MainActor func recordingMaskShadesOnlyOutsideTheSelection() throws {
    _ = NSApplication.shared
    let screen = CGRect(x: -640, y: 80, width: 640, height: 480)
    let region = CGRect(x: 50, y: 60, width: 320, height: 140)
    let mask = try #require(RecordingMask(screenFrame: screen, region: region))
    #expect(mask.ignoresMouseEvents)
    #expect(!mask.canBecomeKey && !mask.canBecomeMain)
    #expect(!mask.isOpaque && !mask.hasShadow)
    #expect(RecordingMask(screenFrame: screen, region: CGRect(origin: .zero, size: screen.size)) == nil)

    let view = try #require(mask.contentView)
    let pixels = try #require(view.bitmapImageRepForCachingDisplay(in: view.bounds))
    view.cacheDisplay(in: view.bounds, to: pixels)
    let scale = CGFloat(pixels.pixelsWide) / view.bounds.width
    func color(_ x: CGFloat, _ y: CGFloat) throws -> NSColor {
        try #require(pixels.colorAt(x: Int(x * scale), y: Int(y * scale))?.usingColorSpace(.sRGB))
    }
    #expect(try color(10, 10).alphaComponent > 0.35)
    #expect(try color(120, 360).alphaComponent > 0.35)
    for (x, y) in [(49, 100), (370, 100), (210, 59), (210, 200)] {
        let inner = try color(CGFloat(x), CGFloat(y))
        #expect(inner.alphaComponent > 0.95)
        #expect(min(inner.redComponent, inner.greenComponent, inner.blueComponent) > 0.95)
    }
    let outer = try color(48, 100)
    #expect(outer.alphaComponent > 0.65)
    #expect(max(outer.redComponent, outer.greenComponent, outer.blueComponent) < 0.05)
    #expect(try color(50, 60).alphaComponent == 0)
    #expect(try color(369, 199).alphaComponent == 0)
    #expect(try color(210, 130).alphaComponent == 0)
}
