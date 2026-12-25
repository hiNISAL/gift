import AppKit
import Testing
@testable import Gift

@MainActor final class SelectorFixture {
    let window: NSWindow
    let view: SelectionView

    init(targets: [CGRect] = []) {
        _ = NSApplication.shared
        let resources = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("src/Gift")
        let size = CGSize(width: 800, height: 600)
        window = NSWindow(contentRect: CGRect(origin: .zero, size: size), styleMask: .borderless, backing: .buffered, defer: false)
        view = SelectionView(size: size, targets: targets, strings: Strings(language: "zh-Hant", resources: resources))
        window.contentView = view
        window.makeFirstResponder(view)
    }

    func event(_ type: NSEvent.EventType, _ x: CGFloat, _ y: CGFloat, clicks: Int = 1) throws -> NSEvent {
        let location = view.convert(CGPoint(x: x, y: y), to: nil)
        return try #require(NSEvent.mouseEvent(with: type, location: location, modifierFlags: [],
                                               timestamp: ProcessInfo.processInfo.systemUptime,
                                               windowNumber: window.windowNumber, context: nil, eventNumber: 1,
                                               clickCount: clicks, pressure: 1))
    }

    func click(_ button: NSButton) throws {
        let center = button.convert(CGPoint(x: button.bounds.midX, y: button.bounds.midY), to: view)
        let hit = try #require(view.hitTest(view.convert(center, to: view.superview)) as? NSButton)
        try #require(hit === button)
        hit.performClick(nil)
    }
}

@Test @MainActor func dragThenClickStartKeepsTheSelectedRegion() throws {
    let fixture = SelectorFixture()
    let view = fixture.view
    var results: [CGRect] = []
    view.confirm = { results.append($0) }
    view.hover(at: CGPoint(x: 400, y: 300))
    #expect(view.actions.isHidden)
    view.mouseDown(with: try fixture.event(.leftMouseDown, 500, 360))
    view.mouseDragged(with: try fixture.event(.leftMouseDragged, 140, 120))
    #expect(view.actions.isHidden)
    view.mouseUp(with: try fixture.event(.leftMouseUp, 140, 120))
    let area = CGRect(x: 140, y: 120, width: 360, height: 240)
    #expect(view.selection == area)
    #expect(!view.actions.isHidden)
    #expect(view.actions.frame.maxX == area.maxX)
    #expect(view.actions.frame.minY > area.maxY)
    #expect(view.actions.startButton.title == "開始錄製")
    try fixture.click(view.actions.startButton)
    #expect(results == [area])
    #expect(view.selection == area)
}

@Test @MainActor func hoverAndPickFrontmostWindowThenCancel() throws {
    let front = CGRect(x: 220, y: 180, width: 260, height: 200)
    let back = CGRect(x: 100, y: 100, width: 600, height: 400)
    let fixture = SelectorFixture(targets: [front, back])
    let view = fixture.view
    var cancelled = false
    view.cancel = { cancelled = true }
    view.mouseMoved(with: try fixture.event(.mouseMoved, 110, 110))
    #expect(view.candidate == back)
    view.mouseMoved(with: try fixture.event(.mouseMoved, 300, 200))
    #expect(view.candidate == front)
    #expect(view.selection == nil && view.actions.isHidden)
    view.mouseDown(with: try fixture.event(.leftMouseDown, 300, 200))
    view.mouseUp(with: try fixture.event(.leftMouseUp, 300, 200))
    #expect(view.selection == front)
    #expect(!view.actions.isHidden)
    try fixture.click(view.actions.cancelButton)
    #expect(cancelled)
}

@Test @MainActor func moveResizeAndReturnToPicking() throws {
    let fixture = SelectorFixture()
    let view = fixture.view
    view.mouseDown(with: try fixture.event(.leftMouseDown, 200, 150))
    view.mouseUp(with: try fixture.event(.leftMouseUp, 500, 400))
    view.mouseDown(with: try fixture.event(.leftMouseDown, 300, 250))
    view.mouseDragged(with: try fixture.event(.leftMouseDragged, 800, 700))
    #expect(view.actions.isHidden)
    view.mouseUp(with: try fixture.event(.leftMouseUp, 800, 700))
    #expect(view.selection == CGRect(x: 500, y: 350, width: 300, height: 250))
    #expect(view.actions.frame.maxY < 350)
    view.mouseDown(with: try fixture.event(.leftMouseDown, 500, 350))
    view.mouseUp(with: try fixture.event(.leftMouseUp, 0, 0))
    #expect(view.selection == view.bounds)
    #expect(view.bounds.contains(view.actions.frame))
    view.rightMouseUp(with: try fixture.event(.rightMouseUp, 100, 100))
    #expect(view.selection == nil && view.actions.isHidden)
    #expect(view.candidate == view.bounds)
}

@Test @MainActor func tinyDragsDoNotStartRecordingAndDoubleClickConfirms() throws {
    let fixture = SelectorFixture()
    let view = fixture.view
    var results: [CGRect] = []
    view.confirm = { results.append($0) }
    view.mouseDown(with: try fixture.event(.leftMouseDown, 120, 100))
    view.mouseUp(with: try fixture.event(.leftMouseUp, 126, 106))
    #expect(view.actions.isHidden && view.selection == nil)
    view.mouseDown(with: try fixture.event(.leftMouseDown, 120, 100))
    view.mouseUp(with: try fixture.event(.leftMouseUp, 440, 280))
    #expect(results.isEmpty)
    view.mouseDown(with: try fixture.event(.leftMouseDown, 220, 160, clicks: 2))
    #expect(results == [CGRect(x: 120, y: 100, width: 320, height: 180)])
}
