import CoreMedia
import CoreVideo
import Foundation
@preconcurrency import ScreenCaptureKit

enum CaptureEvent: Sendable {
    case ready, stop, discard
}

/// One session per selection. The CLI timer and the app's stop button feed the same event stream.
@MainActor package final class ScreenRecorder {
    private let (events, signal) = AsyncThrowingStream<CaptureEvent, Error>.makeStream()

    package init() {}

    private static func content() async throws -> SCShareableContent {
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            throw CaptureError.permission
        }
        return try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
    }

    package func stop(discard: Bool = false) {
        signal.yield(discard ? .discard : .stop)
    }

    package func run(display: Display, region: CGRect, fps: Int = 15, cursor: Bool = true,
                     duration: Double? = nil, onStart: () -> Void = {}) async throws -> Recording? {
        let source = try display.localRect(for: region)
        let content = try await Self.content()
        guard let target = content.displays.first(where: { $0.displayID == display.displayID }),
              target.frame == display.bounds else { throw CaptureError.display }

        let ownApps = content.applications.filter { $0.processID == getpid() }
        let filter = SCContentFilter(display: target, excludingApplications: ownApps, exceptingWindows: [])
        let config = Self.configuration(size: source.size, fps: fps, cursor: cursor)
        config.sourceRect = source
        return try await capture(filter: filter, config: config, duration: duration, onStart: onStart)
    }

    static func configuration(size: CGSize, fps: Int, cursor: Bool) -> SCStreamConfiguration {
        let config = SCStreamConfiguration()
        config.width = Int(size.width)
        config.height = Int(size.height)
        config.minimumFrameInterval = CMTime(value: 1, timescale: CMTimeScale(fps))
        config.showsCursor = cursor
        config.pixelFormat = kCVPixelFormatType_32BGRA
        config.queueDepth = 4
        return config
    }

    func capture(filter: SCContentFilter, config: SCStreamConfiguration,
                 duration: Double?, onStart: () -> Void) async throws -> Recording? {
        let output = try FrameOutput(signal: signal)
        let stream = SCStream(filter: filter, configuration: config, delegate: output)
        try stream.addStreamOutput(output, type: .screen, sampleHandlerQueue: output.queue)
        try await stream.startCapture()

        var timer: Task<Void, Error>? = Task { [signal] in
            try await Task.sleep(for: .seconds(10))
            signal.finish(throwing: CaptureError.noFrames)
        }
        defer {
            timer?.cancel()
            signal.finish()
        }
        var save = false
        do {
            capture: for try await event in events {
                switch event {
                case .ready:
                    timer?.cancel()
                    onStart()
                    if let duration {
                        timer = Task {
                            try await Task.sleep(for: .seconds(duration))
                            stop()
                        }
                    }
                case .stop:
                    save = true
                    break capture
                case .discard:
                    break capture
                }
            }
        } catch {
            try? await stream.stopCapture()
            throw error
        }

        let end = ProcessInfo.processInfo.systemUptime
        try await stream.stopCapture()
        guard save else { return nil }
        return try await output.finish(at: end)
    }
}

// The writer and timestamp are confined to queue. The delegate only touches the thread-safe continuation.
final class FrameOutput: NSObject, SCStreamOutput, SCStreamDelegate, @unchecked Sendable {
    let queue = DispatchQueue(label: "Gift.frames", qos: .userInitiated, autoreleaseFrequency: .workItem)
    private let signal: AsyncThrowingStream<CaptureEvent, Error>.Continuation
    private let writer: GIFWriter
    private var firstTimestamp: Double?
    private var started = 0.0

    init(signal: AsyncThrowingStream<CaptureEvent, Error>.Continuation) throws {
        self.signal = signal
        writer = try GIFWriter()
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        signal.finish(throwing: error)
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer sample: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .screen, sample.isValid,
              let metadata = CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: false)
                  as? [[SCStreamFrameInfo: Any]],
              let status = metadata.first?[.status] as? Int,
              status == SCFrameStatus.complete.rawValue || status == SCFrameStatus.started.rawValue,
              let buffer = sample.imageBuffer else { return }
        append(buffer, at: sample.presentationTimeStamp.seconds)
    }

    func append(_ buffer: CVPixelBuffer, at timestamp: Double) {
        guard timestamp.isFinite else { return }
        guard let image = copyImage(from: buffer) else {
            signal.finish(throwing: CaptureError.encoding)
            return
        }
        if firstTimestamp == nil {
            firstTimestamp = timestamp
            started = ProcessInfo.processInfo.systemUptime
            signal.yield(.ready)
        }
        writer.append(image, at: timestamp)
    }

    // ImageIO can retain submitted images. Give it owned pixels so the stream can
    // reuse its finite pool of IOSurfaces as soon as the callback returns.
    private func copyImage(from buffer: CVPixelBuffer) -> CGImage? {
        guard CVPixelBufferGetPixelFormatType(buffer) == kCVPixelFormatType_32BGRA,
              CVPixelBufferLockBaseAddress(buffer, .readOnly) == kCVReturnSuccess else { return nil }
        defer { CVPixelBufferUnlockBaseAddress(buffer, .readOnly) }

        let stride = CVPixelBufferGetBytesPerRow(buffer)
        let height = CVPixelBufferGetHeight(buffer)
        let space = CVImageBufferGetColorSpace(buffer)?.takeUnretainedValue() ?? CGColorSpaceCreateDeviceRGB()
        let format = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue
        guard let base = CVPixelBufferGetBaseAddress(buffer),
              let bitmap = CGContext(data: nil, width: CVPixelBufferGetWidth(buffer), height: height,
                                     bitsPerComponent: 8, bytesPerRow: stride, space: space, bitmapInfo: format),
              let pixels = bitmap.data else { return nil }
        pixels.copyMemory(from: base, byteCount: stride * height)
        return bitmap.makeImage()
    }

    func finish(at end: Double) async throws -> Recording {
        try await withCheckedThrowingContinuation { result in
            queue.async { [self] in
                result.resume(with: Result {
                    try writer.finish(at: (firstTimestamp ?? 0) + end - started)
                })
            }
        }
    }
}
