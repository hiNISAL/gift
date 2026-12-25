import GiftCore
import SwiftUI

/// The recording task owns both windows and dismisses them together on every exit path.
@MainActor final class RecordingControls {
    let toolbar: NSPanel
    let mask: RecordingMask?

    convenience init?(app: GiftApp, display: Display, region: CGRect) {
        guard let screen = NSScreen.screens.first(where: {
            ($0.deviceDescription[.init("NSScreenNumber")] as? NSNumber)?.uint32Value == display.displayID
        }), let local = try? display.localRect(for: region) else { return nil }
        self.init(app: app, screenFrame: screen.frame, workArea: screen.visibleFrame, region: local)
    }

    init(app: GiftApp, screenFrame: CGRect, workArea: CGRect, region: CGRect) {
        mask = RecordingMask(screenFrame: screenFrame, region: region)
        toolbar = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel],
                          backing: .buffered, defer: false)
        toolbar.level = NSWindow.Level(rawValue: NSWindow.Level.floating.rawValue + 1)
        toolbar.hidesOnDeactivate = false
        toolbar.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        toolbar.isMovableByWindowBackground = true
        toolbar.isOpaque = false
        toolbar.backgroundColor = .clear
        let content = NSHostingView(rootView: RecordingBar(app: app))
        toolbar.contentView = content
        toolbar.setContentSize(content.fittingSize)

        // Convert AppKit's bottom-left work area to the same top-left points as the selection.
        let visible = CGRect(x: workArea.minX - screenFrame.minX, y: screenFrame.maxY - workArea.maxY,
                             width: workArea.width, height: workArea.height)
        let origin = SelectionGeometry.barOrigin(size: toolbar.frame.size, selection: region,
                                                 within: visible.insetBy(dx: 4, dy: 4))
        toolbar.setFrameOrigin(CGPoint(x: screenFrame.minX + origin.x,
                                       y: screenFrame.maxY - origin.y - toolbar.frame.height))
    }

    func show() {
        mask?.orderFrontRegardless()
        toolbar.orderFrontRegardless()
    }

    func hide() {
        mask?.orderOut(nil)
        toolbar.orderOut(nil)
    }
}

/// The mask never handles input. The display stream excludes Gift, and the
/// recording rectangle also stays completely transparent in this window.
final class RecordingMask: NSWindow {
    init?(screenFrame: CGRect, region: CGRect) {
        let bounds = CGRect(origin: .zero, size: screenFrame.size)
        guard bounds.contains(region), !region.isEmpty, region != bounds else { return nil }
        super.init(contentRect: screenFrame, styleMask: .borderless, backing: .buffered, defer: false)
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        isReleasedWhenClosed = false
        ignoresMouseEvents = true
        isExcludedFromWindowsMenu = true
        contentView = MaskView(frame: bounds, region: region)
    }
}

private final class MaskView: NSView {
    private let region: CGRect
    override var isFlipped: Bool { true }

    init(frame: CGRect, region: CGRect) {
        self.region = region
        super.init(frame: frame)
    }

    required init?(coder: NSCoder) { fatalError("MaskView is created programmatically") }

    override func draw(_ dirtyRect: NSRect) {
        let shade = NSBezierPath(rect: bounds)
        shade.windingRule = .evenOdd
        shade.appendRect(region)
        NSColor.black.withAlphaComponent(0.42).setFill()
        shade.fill()

        // Keep both one-point lines outside the recording, even at 1× scale.
        let outer = NSBezierPath(rect: region.insetBy(dx: -1.5, dy: -1.5))
        outer.lineWidth = 1
        NSColor.black.withAlphaComponent(0.5).setStroke()
        outer.stroke()

        let inner = NSBezierPath(rect: region.insetBy(dx: -0.5, dy: -0.5))
        inner.lineWidth = 1
        NSColor.white.setStroke()
        inner.stroke()
    }
}
