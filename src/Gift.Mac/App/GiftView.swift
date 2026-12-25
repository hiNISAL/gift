import GiftCore
import SwiftUI

struct GiftView: View {
    @ObservedObject var app: GiftApp
    private var strings: Strings { app.strings }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let result = app.result {
                preview(result)
            } else {
                home
            }
            if !app.message.isEmpty {
                Text(app.message).foregroundStyle(.secondary).textSelection(.enabled)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.horizontal, 16)
        .padding(.top, 2)
        .padding(.bottom, 16)
        .frame(width: app.result == nil ? 360 : 560)
        .fixedSize(horizontal: false, vertical: true)
    }

    @ViewBuilder private var home: some View {
        HStack(spacing: 10) {
            Image(nsImage: NSApp.applicationIconImage)
                .resizable().frame(width: 42, height: 42)
            VStack(alignment: .leading, spacing: 1) {
                Text("Gift").font(.system(size: 20, weight: .semibold))
                Text(strings("Tagline")).font(.callout).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
            settings
        }

        Button(action: app.toggle) {
            HStack(spacing: 8) {
                Image(systemName: "record.circle").font(.system(size: 16))
                Text(strings("ChooseArea"))
            }.frame(maxWidth: .infinity)
        }
        .buttonStyle(GiftActionStyle(height: 42))
        .keyboardShortcut(.defaultAction)
        .disabled(app.editingShortcut)

        VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 7) {
                Image(systemName: "keyboard").foregroundStyle(.secondary)
                if app.editingShortcut {
                    Text(strings("ShortcutPress")).fontWeight(.medium)
                    Spacer(minLength: 0)
                    Button { app.setShortcut(.standard) } label: {
                        Image(systemName: "arrow.counterclockwise").frame(width: 22, height: 22)
                    }
                    .help(strings("ShortcutReset"))
                    .accessibilityLabel(strings("ShortcutReset"))
                    Button(strings("Cancel"), action: app.cancelShortcutEdit)
                        .help(strings("CancelHint"))
                } else {
                    Text(strings("Shortcut"))
                    Spacer(minLength: 0)
                    shortcutButton
                }
            }
            .buttonStyle(.borderless)
            .frame(minHeight: 22)
            let note = app.shortcutPrompt ?? (app.shortcutRegistered ? "ShortcutHint" : "ShortcutBusy")
            Text(strings(note, "⌃ / ⌥ / ⌘"))
                .font(.callout)
                .foregroundColor(note == "ShortcutHint" || note == "ShortcutInput" ? .secondary : .red)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var shortcutButton: some View {
        Button(action: app.editShortcut) {
            HStack(spacing: 4) {
                ForEach(app.shortcut.keyNames, id: \.self) { key in
                    Text(key).font(.system(size: 12, weight: .medium))
                        .padding(.horizontal, 4)
                        .frame(minWidth: 24, minHeight: 20)
                        .background(.background, in: RoundedRectangle(cornerRadius: 5))
                        .overlay(RoundedRectangle(cornerRadius: 5).strokeBorder(.primary.opacity(0.16)))
                }
                Image(systemName: "pencil").foregroundStyle(.secondary).padding(.leading, 2)
            }
            .fixedSize()
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(strings("ShortcutEdit"))
        .accessibilityLabel(strings("ShortcutEdit"))
        .accessibilityValue(app.shortcut.accessibilityLabel)
    }

    private var settings: some View {
        HStack(spacing: 5) {
            Menu {
                Picker(strings("Language"), selection: $app.language) {
                    Text(strings("System")).tag("system")
                    ForEach(Strings.languages, id: \.self) { tag in
                        Text(Locale(identifier: tag).localizedString(forIdentifier: tag) ?? tag).tag(tag)
                    }
                }.pickerStyle(.inline)
            } label: { Image(systemName: "globe").frame(width: 26, height: 26) }
                .help(strings("Language"))
                .accessibilityLabel(strings("Language"))
            Menu {
                Picker(strings("Theme", strings(app.theme)), selection: $app.theme) {
                    ForEach(["System", "Light", "Dark"], id: \.self) { tag in
                        Text(strings(tag)).tag(tag)
                    }
                }.pickerStyle(.inline)
            } label: {
                Image(systemName: app.theme == "Light" ? "sun.max" : app.theme == "Dark" ? "moon" : "circle.lefthalf.filled")
                    .frame(width: 26, height: 26)
            }
            .help(strings("Theme", strings(app.theme)))
            .accessibilityLabel(strings("Theme", strings(app.theme)))
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .foregroundStyle(.secondary)
        .font(.system(size: 15))
        .fixedSize()
    }

    @ViewBuilder private func preview(_ result: Recording) -> some View {
        HStack(spacing: 8) {
            Button(action: app.home) { Image(systemName: "chevron.left").frame(width: 20, height: 24) }
                .buttonStyle(.borderless)
                .help(strings("OpenGift"))
                .accessibilityLabel(strings("OpenGift"))
                .keyboardShortcut(.cancelAction)
            Text(strings("ResultTitle")).font(.headline)
            Spacer()
            settings
        }

        AnimatedGIF(url: result.url)
            .id(result.path)
            .frame(width: 528, height: min(360, max(120, 528 * CGFloat(result.height) / CGFloat(result.width))))
            .background(.primary.opacity(0.05))
            .clipShape(RoundedRectangle(cornerRadius: 9))
            .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(.primary.opacity(0.08)))

        HStack(spacing: 7) {
            Text("\(result.width) × \(result.height)")
            Text("·")
            Text(strings("Duration", result.durationSeconds.formatted(.number.precision(.fractionLength(1)))))
            Text("·")
            Text(strings(result.frameCount == 1 ? "Frame" : "Frames", String(result.frameCount)))
            Spacer()
            Text(ByteCountFormatter.string(fromByteCount: result.bytes, countStyle: .file))
            Button {
                NSWorkspace.shared.activateFileViewerSelecting([result.url])
            } label: { Image(systemName: "folder") }
                .buttonStyle(.borderless)
                .help(strings("ShowFolder"))
                .accessibilityLabel(strings("ShowFolder"))
        }.font(.callout).foregroundStyle(.secondary)

        HStack(spacing: 10) {
            Button(action: app.toggle) { Label(strings("Again"), systemImage: "arrow.counterclockwise") }
                .buttonStyle(.borderless)
            Spacer()
            Button(action: app.saveGIF) { Label(strings("Save"), systemImage: "square.and.arrow.down") }
                .controlSize(.large)
            Button(action: app.copyGIF) { Label(strings("Copy"), systemImage: "doc.on.doc") }
                .buttonStyle(GiftActionStyle())
        }
    }
}

private struct AnimatedGIF: NSViewRepresentable {
    let url: URL
    func makeNSView(context: Context) -> NSImageView {
        let view = NSImageView()
        view.imageScaling = .scaleProportionallyUpOrDown
        view.animates = true
        view.image = NSImage(contentsOf: url)
        return view
    }
    func updateNSView(_ view: NSImageView, context: Context) {}
}
