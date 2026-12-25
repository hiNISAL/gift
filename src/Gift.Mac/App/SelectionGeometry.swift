import AppKit

// Coordinates are display-local points, measured from the top left.
enum SelectionGeometry {
    static func usable(_ rect: CGRect) -> Bool {
        rect.width >= 8 && rect.height >= 8
    }

    static func barOrigin(size: CGSize, selection: CGRect, within bounds: CGRect) -> CGPoint {
        let gap: CGFloat = 8
        var y = selection.maxY + gap
        if y + size.height > bounds.maxY {
            y = selection.minY - gap - size.height
            if y < bounds.minY { y = selection.maxY - gap - size.height }
        }
        return CGPoint(x: max(bounds.minX, min(selection.maxX - size.width, bounds.maxX - size.width)),
                       y: max(bounds.minY, min(y, bounds.maxY - size.height)))
    }

    static func moved(_ rect: CGRect, by delta: CGPoint, within bounds: CGRect) -> CGRect {
        let x = max(bounds.minX, min(rect.minX + delta.x, bounds.maxX - rect.width))
        let y = max(bounds.minY, min(rect.minY + delta.y, bounds.maxY - rect.height))
        return CGRect(origin: CGPoint(x: x, y: y), size: rect.size)
    }

    enum Drag {
        case create
        case move(CGRect)
        case resize(CGRect, horizontal: Int, vertical: Int)

        init(at point: CGPoint, selection: CGRect?) {
            let tolerance: CGFloat = 6
            guard let rect = selection, rect.insetBy(dx: -tolerance, dy: -tolerance).contains(point) else {
                self = .create
                return
            }
            // -1 moves the first edge, 1 the last, 0 leaves the axis alone.
            func edge(_ coordinate: CGFloat, _ low: CGFloat, _ high: CGFloat) -> Int {
                let first = abs(coordinate - low), last = abs(coordinate - high)
                return min(first, last) <= tolerance ? (first <= last ? -1 : 1) : 0
            }
            let x = edge(point.x, rect.minX, rect.maxX)
            let y = edge(point.y, rect.minY, rect.maxY)
            self = x == 0 && y == 0 ? .move(rect) : .resize(rect, horizontal: x, vertical: y)
        }

        func rect(from start: CGPoint, to end: CGPoint, within bounds: CGRect) -> CGRect {
            let delta = CGPoint(x: end.x - start.x, y: end.y - start.y)
            switch self {
            case .create:
                return CGRect(origin: start, size: CGSize(width: delta.x, height: delta.y))
                    .standardized.intersection(bounds)
            case .move(let rect):
                return SelectionGeometry.moved(rect, by: delta, within: bounds)
            case let .resize(rect, x, y):
                let left = rect.minX + (x == -1 ? delta.x : 0)
                let right = rect.maxX + (x == 1 ? delta.x : 0)
                let top = rect.minY + (y == -1 ? delta.y : 0)
                let bottom = rect.maxY + (y == 1 ? delta.y : 0)
                return CGRect(x: left, y: top, width: right - left, height: bottom - top)
                    .standardized.intersection(bounds)
            }
        }

        @MainActor var cursor: NSCursor {
            switch self {
            case .create: .crosshair
            case .move: .openHand
            case .resize(_, 0, _): .resizeUpDown
            case .resize(_, _, 0): .resizeLeftRight
            case .resize: .crosshair
            }
        }
    }
}
