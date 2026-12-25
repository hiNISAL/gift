import AppKit
import UniformTypeIdentifiers

package struct Recording: Encodable, Sendable {
    package private(set) var path: String
    package let width: Int
    package let height: Int
    package let frameCount: Int
    package let durationSeconds: Double
    package let bytes: Int64

    package var url: URL { URL(fileURLWithPath: path) }

    // File URLs preserve the animation in Finder. Chat clients can also request the GIF bytes.
    @MainActor package func copy() throws {
        let item = NSPasteboardItem()
        let data = try Data(contentsOf: url, options: .mappedIfSafe)
        item.setData(data, forType: .init(UTType.gif.identifier))
        item.setString(url.absoluteString, forType: .fileURL)
        let board = NSPasteboard.general
        board.clearContents()
        guard board.writeObjects([item]) else { throw CaptureError.clipboard }
    }

    @discardableResult package func save(to destination: URL) throws -> Recording {
        // copyItem also rejects a destination created while the recording was running.
        try FileManager.default.copyItem(at: url, to: destination)
        var saved = self
        saved.path = destination.path
        return saved
    }
}

package enum CaptureError: LocalizedError {
    case permission, display, noFrames, encoding, clipboard

    package var errorDescription: String? {
        switch self {
        case .permission: "Allow screen recording in System Settings → Privacy & Security, then reopen the app."
        case .display: "Select a region within one connected display."
        case .noFrames: "No screen frames were received."
        case .encoding: "Could not write the GIF."
        case .clipboard: "Could not copy the GIF to the clipboard."
        }
    }
}

package struct Display: Encodable, Sendable {
    package let id: Int
    package let displayID: CGDirectDisplayID
    package let bounds: CGRect
    package let scale: CGFloat

    @MainActor package static var all: [Display] {
        NSScreen.screens.enumerated().compactMap { index, screen in
            guard let number = screen.deviceDescription[.init("NSScreenNumber")] as? NSNumber else { return nil }
            let id = number.uint32Value
            return Display(id: index + 1, displayID: id, bounds: CGDisplayBounds(id), scale: screen.backingScaleFactor)
        }
    }

    // Quartz and ScreenCaptureKit use a top-left origin. SCStream takes display-local points.
    package func localRect(for region: CGRect) throws -> CGRect {
        guard bounds.contains(region), region.width >= 8, region.height >= 8,
              region.width <= 65535, region.height <= 65535 else { throw CaptureError.display }
        return region.offsetBy(dx: -bounds.minX, dy: -bounds.minY)
    }

    package func encode(to encoder: Encoder) throws {
        var values = encoder.container(keyedBy: CodingKeys.self)
        try values.encode(id, forKey: .id)
        try values.encode(Int(bounds.minX), forKey: .x)
        try values.encode(Int(bounds.minY), forKey: .y)
        try values.encode(Int(bounds.width), forKey: .width)
        try values.encode(Int(bounds.height), forKey: .height)
        try values.encode(scale, forKey: .scale)
    }

    private enum CodingKeys: CodingKey { case id, x, y, width, height, scale }
}
