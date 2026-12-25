import AppKit
import GiftCore

private final class SelectorWindow: NSWindow {
    override var canBecomeKey: Bool { true }
}

/// One overlay per display. Only the display being edited can show a selection or action bar.
@MainActor final class Selection {
    private var windows: [NSWindow] = []

    init(strings: Strings, confirm: @escaping (Display, CGRect) -> Void, cancel: @escaping () -> Void) {
        // Window server order is front to back. Query before any overlays appear.
        let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
            as? [[String: Any]] ?? []
        let frames: [CGRect] = list.compactMap { item in
            guard item[kCGWindowLayer as String] as? Int == 0,
                  item[kCGWindowOwnerPID as String] as? Int32 != getpid(),
                  (item[kCGWindowAlpha as String] as? CGFloat ?? 1) > 0,
                  let bounds = item[kCGWindowBounds as String] as? NSDictionary else { return nil }
            return CGRect(dictionaryRepresentation: bounds)
        }

        for (display, screen) in zip(Display.all, NSScreen.screens) {
            let window = SelectorWindow(contentRect: screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
            window.level = .screenSaver
            window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            window.isOpaque = false
            // A completely transparent hole can pass mouse events to the app underneath.
            window.backgroundColor = .black.withAlphaComponent(0.01)
            window.hasShadow = false
            window.isReleasedWhenClosed = false
            window.acceptsMouseMovedEvents = true
            let targets = frames.map { $0.offsetBy(dx: -display.bounds.minX, dy: -display.bounds.minY) }
            let view = SelectionView(size: screen.frame.size, targets: targets, strings: strings)
            view.onEdit = { [weak self] owner in
                for case let other as SelectionView in self?.windows.compactMap(\.contentView) ?? [] where other !== owner {
                    other.reset(suppressed: owner != nil)
                }
            }
            view.confirm = { rect in
                confirm(display, rect.offsetBy(dx: display.bounds.minX, dy: display.bounds.minY))
            }
            view.cancel = cancel
            window.contentView = view
            window.makeFirstResponder(view)
            window.orderFrontRegardless()
            windows.append(window)
        }
        let current = windows.first { $0.frame.contains(NSEvent.mouseLocation) } ?? windows.first
        current?.makeKey()
        if let view = current?.contentView as? SelectionView, let current {
            view.hover(at: view.convert(current.mouseLocationOutsideOfEventStream, from: nil))
        }
    }

    func close() {
        windows.forEach { $0.orderOut(nil) }
        windows.removeAll()
    }
}

final class SelectionView: NSView {
    private let targets: [CGRect]
    private let hint: String
    let actions = SelectionActions()
    var confirm: ((CGRect) -> Void)?
    var cancel: (() -> Void)?
    var onEdit: ((SelectionView?) -> Void)?

    private(set) var candidate: CGRect?
    private(set) var selection: CGRect?
    private var suppressed = false
    private var drag: SelectionGeometry.Drag?
    private var start = CGPoint.zero
    private var moved = false

    init(size: CGSize, targets: [CGRect], strings: Strings) {
        let frame = CGRect(origin: .zero, size: size)
        self.targets = targets.map { $0.integral.intersection(frame) }.filter(SelectionGeometry.usable)
        hint = strings("SelectHint")
        super.init(frame: frame)
        actions.configure(strings: strings, target: self, start: #selector(accept), cancel: #selector(dismiss))
        actions.isHidden = true
        addSubview(actions)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.activeAlways, .inVisibleRect, .mouseEnteredAndExited, .mouseMoved],
                                       owner: self, userInfo: nil))
    }

    required init?(coder: NSCoder) { fatalError("SelectionView is created programmatically") }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    func reset(suppressed: Bool) {
        self.suppressed = suppressed
        selection = nil
        candidate = nil
        drag = nil
        updateOverlay()
    }

    private func updateOverlay() {
        actions.isHidden = selection == nil || drag != nil
        if let selection, !actions.isHidden {
            actions.setFrameOrigin(SelectionGeometry.barOrigin(size: actions.frame.size, selection: selection,
                                                               within: bounds.insetBy(dx: 4, dy: 4)))
        }
        needsDisplay = true
    }

    func hover(at point: CGPoint) {
        guard drag == nil, !suppressed else { return }
        if selection == nil {
            if window?.isKeyWindow == false { window?.makeKey() }
            let next = targets.first { $0.contains(point) } ?? bounds
            if next != candidate {
                candidate = next
                needsDisplay = true
            }
        }
        if !actions.isHidden && actions.frame.contains(point) {
            NSCursor.arrow.set()
        } else {
            SelectionGeometry.Drag(at: point, selection: selection).cursor.set()
        }
    }

    private func point(_ event: NSEvent) -> CGPoint {
        let p = convert(event.locationInWindow, from: nil)
        return CGPoint(x: p.x.rounded(), y: p.y.rounded())
    }

    override func mouseEntered(with event: NSEvent) { hover(at: point(event)) }
    override func mouseMoved(with event: NSEvent) { hover(at: point(event)) }
    override func mouseExited(with event: NSEvent) {
        candidate = nil
        needsDisplay = true
    }

    override func mouseDown(with event: NSEvent) {
        window?.makeKey()
        window?.makeFirstResponder(self)
        start = point(event)
        if event.clickCount == 2, selection?.contains(start) == true {
            accept()
            return
        }
        suppressed = false
        onEdit?(self)
        drag = SelectionGeometry.Drag(at: start, selection: selection)
        moved = false
        candidate = nil
        updateOverlay()
    }

    override func mouseDragged(with event: NSEvent) {
        guard let drag else { return }
        let end = point(event)
        if case .create = drag, !moved, max(abs(end.x - start.x), abs(end.y - start.y)) < 4 { return }
        moved = true
        selection = drag.rect(from: start, to: end, within: bounds)
        updateOverlay()
    }

    override func mouseUp(with event: NSEvent) {
        guard let drag else { return }
        let end = point(event)
        if moved || max(abs(end.x - start.x), abs(end.y - start.y)) >= 4 {
            selection = drag.rect(from: start, to: end, within: bounds)
        } else if selection == nil {
            selection = targets.first { $0.contains(start) } ?? bounds
        }
        self.drag = nil
        if let selection, !SelectionGeometry.usable(selection) {
            reset(suppressed: false)
            onEdit?(nil)
        }
        updateOverlay()
        hover(at: end)
    }

    override func rightMouseUp(with event: NSEvent) {
        guard drag == nil else { return }
        if selection == nil { dismiss(); return }
        reset(suppressed: false)
        onEdit?(nil)
        hover(at: point(event))
    }

    @objc private func accept() {
        guard drag == nil, let area = selection ?? candidate, SelectionGeometry.usable(area) else { return }
        confirm?(area)
    }

    @objc private func dismiss() { cancel?() }

    override func keyDown(with event: NSEvent) {
        switch event.keyCode {
        case 53: dismiss()
        case 36, 49, 76: accept()
        case 123...126:
            guard drag == nil, let selection else { return }
            let step: CGFloat = event.modifierFlags.contains(.shift) ? 10 : 1
            let x = event.keyCode == 123 ? -step : event.keyCode == 124 ? step : 0
            let y = event.keyCode == 126 ? -step : event.keyCode == 125 ? step : 0
            self.selection = SelectionGeometry.moved(selection, by: CGPoint(x: x, y: y), within: bounds)
            updateOverlay()
        default: super.keyDown(with: event)
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        let shown = selection ?? candidate
        let shade = NSBezierPath(rect: bounds)
        shade.windingRule = .evenOdd
        if let shown, !shown.isEmpty { shade.appendRect(shown) }
        NSColor.black.withAlphaComponent(0.42).setFill()
        shade.fill()

        var badge = CGRect.zero
        if let rect = shown, !rect.isEmpty {
            let color = NSColor.white.withAlphaComponent(selection == nil ? 0.72 : 1)
            color.setStroke()
            let edge = NSBezierPath(rect: rect.insetBy(dx: 1, dy: 1))
            edge.lineWidth = 2
            edge.stroke()
            if selection != nil && drag == nil {
                for x in [rect.minX, rect.midX, rect.maxX] {
                    for y in [rect.minY, rect.midY, rect.maxY] where x != rect.midX || y != rect.midY {
                        let handle = NSBezierPath(roundedRect: CGRect(x: x - 4, y: y - 4, width: 8, height: 8),
                                                  xRadius: 2, yRadius: 2)
                        NSColor(white: 0.25, alpha: 1).setFill()
                        handle.fill()
                        handle.lineWidth = 1.5
                        handle.stroke()
                    }
                }
            }
            badge = drawLabel("\(Int(rect.width)) × \(Int(rect.height))", near: rect)
        }
        if selection == nil && drag == nil && candidate != nil {
            drawLabel(hint, avoid: badge)
        }
    }

    @discardableResult private func drawLabel(_ text: String, near rect: CGRect? = nil, avoid: CGRect = .zero) -> CGRect {
        let font = rect == nil ? NSFont.systemFont(ofSize: 14, weight: .medium) : .monospacedDigitSystemFont(ofSize: 12, weight: .medium)
        let label = NSAttributedString(string: text, attributes: [.foregroundColor: NSColor.white, .font: font])
        let pad: CGFloat = rect == nil ? 14 : 8
        let size = label.size()
        var box = CGRect(x: 0, y: 0, width: ceil(size.width) + 2 * pad, height: ceil(size.height) + pad)
        if let rect {
            box.origin.x = min(rect.minX + (rect.minY < box.height + 8 ? 8 : 0), bounds.maxX - box.width - 4)
            box.origin.y = rect.minY < box.height + 8 ? rect.minY + 8 : rect.minY - box.height - 6
            if !actions.isHidden && actions.frame.intersects(box) {
                box.origin.y = actions.frame.minY - box.height - 4
            }
        } else {
            box.origin = CGPoint(x: bounds.midX - box.width / 2, y: 36)
            if box.intersects(avoid.insetBy(dx: -8, dy: -8)) { box.origin.y = bounds.maxY - box.height - 36 }
        }
        NSColor.black.withAlphaComponent(0.82).setFill()
        NSBezierPath(roundedRect: box, xRadius: pad, yRadius: pad).fill()
        label.draw(at: CGPoint(x: box.minX + pad, y: box.minY + pad / 2))
        return box
    }
}

/// Real controls own their mouse events. Clicks on the bar's padding must not start a drag.
final class SelectionActions: NSView {
    let startButton = NSButton()
    let cancelButton = NSButton()

    func configure(strings: Strings, target: AnyObject, start: Selector, cancel: Selector) {
        startButton.title = strings("StartRecording")
        startButton.image = NSImage(systemSymbolName: "record.circle", accessibilityDescription: nil)
        startButton.imagePosition = .imageLeading
        startButton.bezelColor = .giftAction
        startButton.action = start
        startButton.toolTip = strings("StartHint")
        cancelButton.title = strings("Cancel")
        cancelButton.action = cancel
        cancelButton.toolTip = strings("CancelHint")
        var x: CGFloat = 6
        for button in [startButton, cancelButton] {
            button.target = target
            button.bezelStyle = .rounded
            button.controlSize = .large
            button.sizeToFit()
            button.setFrameOrigin(CGPoint(x: x, y: 6))
            addSubview(button)
            x = button.frame.maxX + 6
        }
        setFrameSize(CGSize(width: x, height: max(startButton.frame.height, cancelButton.frame.height) + 12))
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.windowBackgroundColor.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 12, yRadius: 12).fill()
    }

    override func mouseDown(with event: NSEvent) {}
    override func mouseUp(with event: NSEvent) {}
    override func resetCursorRects() { addCursorRect(bounds, cursor: .arrow) }
}
