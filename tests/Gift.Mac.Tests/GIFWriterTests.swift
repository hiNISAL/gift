import Foundation
import ImageIO
import Testing
@testable import GiftCore

private func frame(_ red: CGFloat) throws -> CGImage {
    let context = try #require(CGContext(data: nil, width: 64, height: 32, bitsPerComponent: 8, bytesPerRow: 0,
                                         space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue))
    context.setFillColor(red: red, green: 0, blue: 0, alpha: 1)
    context.fill(CGRect(x: 0, y: 0, width: 64, height: 32))
    return try #require(context.makeImage())
}

@Test func encodesAnAnimatedGIFWithRealFrameTiming() throws {
    let writer = try GIFWriter()
    for n in 0..<15 {
        writer.append(try frame(CGFloat(n) / 14), at: 20 + Double(n) / 15)
    }
    let result = try writer.finish(at: 21.5)
    defer { try? FileManager.default.removeItem(at: result.url) }
    #expect(result.durationSeconds == 1.5)
    #expect(result.frameCount == 15)
    let source = try #require(CGImageSourceCreateWithURL(result.url as CFURL, nil))
    #expect(CGImageSourceGetCount(source) == 15)
    let properties = try #require(CGImageSourceCopyProperties(source, nil) as? [CFString: Any])
    let gif = try #require(properties[kCGImagePropertyGIFDictionary] as? [CFString: Any])
    #expect(gif[kCGImagePropertyGIFLoopCount] as? Int == 0)

    var duration = 0.0
    for index in 0..<15 {
        let image = try #require(CGImageSourceCreateImageAtIndex(source, index, nil))
        #expect(image.width == 64 && image.height == 32)
        let properties = try #require(CGImageSourceCopyPropertiesAtIndex(source, index, nil) as? [CFString: Any])
        let gif = try #require(properties[kCGImagePropertyGIFDictionary] as? [CFString: Any])
        duration += try #require(gif[kCGImagePropertyGIFUnclampedDelayTime] as? Double)
    }
    #expect(abs(duration - 1.5) < 0.001)
}

@Test func splitsLongPausesAndRejectsEmptyCapture() throws {
    let writer = try GIFWriter()
    #expect(throws: CaptureError.noFrames) { try writer.finish(at: 0) }
    writer.append(try frame(1), at: 10)
    let result = try writer.finish(at: 665.36)
    defer { try? FileManager.default.removeItem(at: result.url) }
    #expect(result.frameCount == 2)
    #expect(result.durationSeconds == 655.36)
}

@Test func savingNeverOverwritesAnExistingFile() throws {
    let writer = try GIFWriter()
    writer.append(try frame(1), at: 0)
    let result = try writer.finish(at: 0.5)
    defer { try? FileManager.default.removeItem(at: result.url) }
    let destination = result.url.deletingLastPathComponent().appendingPathComponent("\(UUID()).gif")
    let saved = try result.save(to: destination)
    defer { try? FileManager.default.removeItem(at: destination) }
    #expect(saved.path == destination.path)
    #expect(throws: (any Error).self) { try result.save(to: destination) }
    #expect(try Data(contentsOf: saved.url) == Data(contentsOf: result.url))
}
