// What the app hands to the widget. The app writes it (src/Screens/PhoneWidget.cs) and the widget only shows it.
import Foundation
import Security

struct Snapshot: Decodable {
    struct Coming: Decodable, Hashable {
        let what: String
        let when: String
        let amount: String
    }

    /// The numbers from one moment on. There is one for now and one for every game day that will pass.
    struct Entry: Decodable {
        let at: Double
        let date: String
        let worth: String
        let short: String
        let change: String
        let way: Int
        let line: [Double]
        let next: [Coming]
    }

    let version: Int
    let up: Int
    let down: Int
    let goal: String?
    let goalPart: Double?
    let entries: [Entry]

    static func read(_ data: Data) -> Snapshot? {
        guard let found = try? JSONDecoder().decode(Snapshot.self, from: data), found.version == 1, !found.entries.isEmpty else { return nil }
        return found
    }

    /// The app and the widget share one place in the phone's keychain. Nobody else can read it, and nothing leaves the phone.
    static func load() -> Snapshot? {
        let query: [CFString: Any] = [
            kSecClass: kSecClassGenericPassword, kSecAttrService: "widget", kSecAttrAccount: "snapshot",
            kSecReturnData: true, kSecMatchLimit: kSecMatchLimitOne,
        ]
        var found: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &found) == errSecSuccess, let data = found as? Data else { return nil }
        return read(data)
    }

    /// For the widget gallery, before there is a game to show.
    static let example = Snapshot(
        version: 1, up: 0x5aa9f7, down: 0xf08a45, goal: "Goal: $10 million", goalPart: 124,
        entries: [Entry(
            at: 0, date: "March 4, 2031", worth: "$1,248,300", short: "$1.2M", change: "$38.4K", way: 1,
            line: [0, 40, 30, 90, 160, 150, 230, 290, 270, 340, 420, 390, 380, 470, 540, 610, 590, 680, 740, 720, 810, 860, 930, 910, 1000],
            next: [Coming(what: "Rent", when: "In 3 days", amount: "-$2,400"), Coming(what: "Pay", when: "In 6 days", amount: "+$5,150"), Coming(what: "Tax bill", when: "April 15, 2031", amount: "-$8,020")])])
}
