import CoreVideo
import Foundation
import ImageIO
import Testing
@testable import GiftCore

// Feed the same BGRA format as ScreenCaptureKit, without requiring access to the user's desktop.
@Test func convertsStreamBuffersAndSignalsReadyOnce() async throws {
    let (events, signal) = AsyncThrowingStream<CaptureEvent, Error>.makeStream()
    let output = try FrameOutput(signal: signal)
    let frameCount = 15
    let start = ProcessInfo.processInfo.systemUptime
    try output.queue.sync {
        // A retained input frame must not exhaust the same four-buffer pool used by the app.
        let attributes = [kCVPixelBufferWidthKey: 120, kCVPixelBufferHeightKey: 64,
                          kCVPixelBufferPixelFormatTypeKey: Int(kCVPixelFormatType_32BGRA)] as CFDictionary
        let limit = [kCVPixelBufferPoolAllocationThresholdKey: 4] as CFDictionary
        var createdPool: CVPixelBufferPool?
        let status = CVPixelBufferPoolCreate(nil, nil, attributes, &createdPool)
        try #require(status == kCVReturnSuccess)
        let pool = try #require(createdPool)
        for index in 0..<frameCount {
            try autoreleasepool {
                var pixelBuffer: CVPixelBuffer?
                let status = CVPixelBufferPoolCreatePixelBufferWithAuxAttributes(nil, pool, limit, &pixelBuffer)
                try #require(status == kCVReturnSuccess)
                let buffer = try #require(pixelBuffer)
                CVPixelBufferLockBaseAddress(buffer, [])
                let pixels = try #require(CVPixelBufferGetBaseAddress(buffer))
                let color: UInt32 = [0xffff0000, 0xff00ff00, 0xff0000ff][index % 3]
                pixels.assumingMemoryBound(to: UInt32.self).update(repeating: color, count: CVPixelBufferGetDataSize(buffer) / 4)
                CVPixelBufferUnlockBaseAddress(buffer, [])
                output.append(buffer, at: 100 + Double(index) / 10)
            }
        }
    }
    signal.finish()
    var starts = 0
    for try await event in events {
        if case .ready = event { starts += 1 }
    }
    #expect(starts == 1)
    let result = try await output.finish(at: start + Double(frameCount) / 10)
    defer { try? FileManager.default.removeItem(at: result.url) }
    let source = try #require(CGImageSourceCreateWithURL(result.url as CFURL, nil))
    #expect(CGImageSourceGetCount(source) == frameCount)
    for index in 0..<frameCount {
        let rgb = try decodedPixel(source, index)
        #expect(rgb[index % 3] > 240)
    }
}

func decodedPixel(_ source: CGImageSource, _ index: Int) throws -> [UInt8] {
    let image = try #require(CGImageSourceCreateImageAtIndex(source, index, nil))
    let context = try #require(CGContext(data: nil, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4,
                                         space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue))
    context.draw(image, in: CGRect(x: 0, y: 0, width: 1, height: 1))
    let pixel = try #require(context.data)
    return (0..<3).map { pixel.load(fromByteOffset: $0, as: UInt8.self) }
}
