import Foundation
import ImageIO
import UniformTypeIdentifiers

/// Called only on the stream's serial output queue. Keep one frame until its delay is known.
final class GIFWriter {
    private let url: URL
    private var destination: CGImageDestination?
    private var pending: CGImage?
    private var origin = 0.0
    private var elapsed = 0
    private var count = 0

    init(directory: URL = FileManager.default.temporaryDirectory) throws {
        url = directory.appendingPathComponent("Gift_\(UUID()).gif")
        // Zero lets ImageIO write a sequence whose final frame count isn't known yet.
        guard let output = CGImageDestinationCreateWithURL(url as CFURL, UTType.gif.identifier as CFString, 0, nil)
        else { throw CaptureError.encoding }
        destination = output
        CGImageDestinationSetProperties(output, [
            kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]
        ] as CFDictionary)
    }

    func append(_ image: CGImage, at time: Double) {
        if let pending {
            write(pending, until: time)
        } else {
            origin = time
        }
        pending = image
    }

    private func write(_ image: CGImage, until time: Double) {
        guard let destination else { return }
        // Round total time, not each frame. GIF has a 16-bit delay in hundredths of a second.
        let target = max(elapsed + 2, Int(((time - origin) * 100).rounded()))
        while elapsed < target {
            let remaining = target - elapsed
            let delay = remaining > 65535 ? min(remaining - 2, 65535) : remaining
            CGImageDestinationAddImage(destination, image, [
                kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFDelayTime: Double(delay) / 100]
            ] as CFDictionary)
            elapsed += delay
            count += 1
        }
    }

    func finish(at time: Double) throws -> Recording {
        guard let pending, let destination else { throw CaptureError.noFrames }
        write(pending, until: time)
        guard CGImageDestinationFinalize(destination) else { throw CaptureError.encoding }
        let size = try url.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
        guard size > 0 else { throw CaptureError.encoding }
        self.pending = nil
        self.destination = nil
        return Recording(path: url.path, width: pending.width, height: pending.height,
                         frameCount: count, durationSeconds: Double(elapsed) / 100, bytes: Int64(size))
    }

    deinit {
        // The file survives a successful finish so it can be pasted after the app closes.
        if destination != nil {
            destination = nil
            try? FileManager.default.removeItem(at: url)
        }
    }
}
