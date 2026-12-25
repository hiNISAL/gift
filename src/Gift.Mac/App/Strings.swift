import Foundation

/// Read the same Loc.* resources as the Windows app. The bundle script copies the XAML verbatim.
struct Strings {
    static let languages = ["en-US", "en-GB", "zh-Hans", "zh-Hant", "id", "ja", "ko", "de",
                            "es", "fr", "it", "pt-BR", "ru", "th", "tr", "vi"]
    private let values: [String: String]

    init(language: String, resources: URL? = Bundle.main.resourceURL) {
        let preferred = Bundle.preferredLocalizations(from: Self.languages, forPreferences: Locale.preferredLanguages)
        let system = preferred.first ?? "en-US"
        let tag = Self.languages.contains(language) ? language : system
        let url = resources?.appendingPathComponent("Languages/\(tag).xaml")
        let root = url.flatMap { try? XMLDocument(contentsOf: $0).rootElement() }
        var translations: [String: String] = [:]
        for case let element as XMLElement in root?.children ?? [] {
            if let key = element.attributes?.first(where: { $0.localName == "Key" })?.stringValue,
               key.hasPrefix("Loc."), let text = element.stringValue {
                translations[String(key.dropFirst(4))] = text
            }
        }
        switch tag {
        case "zh-Hant":
            translations["ScreenPermission"] = "請在「系統設定 → 隱私權與安全性」允許 Gift 錄製螢幕，然後重新開啟 Gift。"
            translations["OpenSettings"] = "開啟系統設定…"
        case "zh-Hans":
            translations["ScreenPermission"] = "请在“系统设置 → 隐私与安全性”中允许 Gift 录制屏幕，然后重新打开 Gift。"
            translations["OpenSettings"] = "打开系统设置…"
        default:
            translations["ScreenPermission"] = "Allow Gift to record the screen in System Settings → Privacy & Security, then reopen Gift."
            translations["OpenSettings"] = "Open System Settings…"
        }
        values = translations
    }

    func callAsFunction(_ key: String, _ value: String = "") -> String {
        (values[key] ?? key).replacingOccurrences(of: "{0}", with: value)
            .replacingOccurrences(of: "{0:0.0}", with: value)
    }
}
