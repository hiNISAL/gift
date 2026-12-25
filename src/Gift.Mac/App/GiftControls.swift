import SwiftUI

// Share Gift's neutral action colors between SwiftUI windows and AppKit selection controls.
extension NSColor {
    static let giftAction = NSColor(name: nil) { appearance in
        let value: CGFloat = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? 0.90 : 0.19
        return NSColor(srgbRed: value, green: value, blue: value, alpha: 1)
    }
}

struct GiftActionStyle: ButtonStyle {
    var height: CGFloat = 30
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.isEnabled) private var enabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: height >= 40 ? 14 : 13, weight: .semibold))
            .padding(.horizontal, 14)
            .frame(height: height)
            .foregroundStyle(colorScheme == .dark ? Color(white: 0.14) : .white)
            .background(Color(nsColor: .giftAction), in: RoundedRectangle(cornerRadius: 9, style: .continuous))
            .contentShape(Rectangle())
            .opacity(enabled ? (configuration.isPressed ? 0.72 : 1) : 0.45)
    }
}

struct RecordingBar: View {
    @ObservedObject var app: GiftApp

    var body: some View {
        HStack(spacing: 8) {
            HStack(spacing: 7) {
                if let start = app.startedAt {
                    Circle().fill(.red).frame(width: 8, height: 8)
                    Text(start, style: .timer)
                        .font(.system(size: 13, weight: .medium).monospacedDigit())
                } else {
                    ProgressView().controlSize(.small)
                }
            }
            .frame(minWidth: 58)
            Button(action: app.stop) {
                HStack(spacing: 6) {
                    Image(systemName: "stop.fill").font(.system(size: 10))
                    Text(app.strings("Stop"))
                }
            }
            .buttonStyle(GiftActionStyle(height: 28))
            .disabled(app.startedAt == nil)
            .help(app.strings("StopHint"))
            Button(action: app.discard) {
                Image(systemName: "trash").frame(width: 25, height: 28).contentShape(Rectangle())
            }
            .buttonStyle(.borderless)
            .help(app.strings("Discard"))
            .accessibilityLabel(app.strings("Discard"))
        }
        .padding(.leading, 12).padding(.trailing, 6).padding(.vertical, 5)
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
        .fixedSize()
    }
}
