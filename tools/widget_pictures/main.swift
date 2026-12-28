// Draws the widget as pictures on a Mac, from what the game wrote: pictures <widget.json> <output folder>
// (tools/Cli writes that file: tycoon screens content/eras/modern <folder> --only-alerts 1)
import AppKit
import SwiftUI

let arguments = CommandLine.arguments
guard arguments.count == 3, let data = FileManager.default.contents(atPath: arguments[1]), let snapshot = Snapshot.read(data) else {
    print("The widget cannot read that file.")
    exit(1)
}

@MainActor func draw<Content: View>(_ name: String, _ width: CGFloat, _ height: CGFloat, corner: CGFloat, background: Color, _ content: Content) {
    let picture = ImageRenderer(content: content.frame(width: width, height: height).background(background).clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous)))
    picture.scale = 3
    guard let image = picture.cgImage, let png = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]) else {
        print(name + " could not be drawn.")
        exit(1)
    }
    try! png.write(to: URL(fileURLWithPath: arguments[2]).appendingPathComponent(name + ".png"))
    print("\(name): \(image.width) by \(image.height)")
}

MainActor.assumeIsolated {
    // The sizes on an iPhone Pro Max, and the smallest ones, on an iPhone SE.
    let phones: [(name: String, small: CGFloat, wide: CGFloat, tall: CGFloat)] = [("large", 170, 364, 382), ("little", 148, 321, 324)]
    for (index, entry) in [snapshot.entries[0], snapshot.entries[snapshot.entries.count - 1]].enumerated() {
        let shown = Shown(snapshot: snapshot, entry: entry), when = index == 0 ? "now" : "later"
        for phone in phones {
            draw("\(when)-\(phone.name)-small", phone.small, phone.small, corner: 24, background: Look.background, SmallView(shown: shown).padding(16))
            draw("\(when)-\(phone.name)-medium", phone.wide, phone.small, corner: 24, background: Look.background, MediumView(shown: shown).padding(16))
            draw("\(when)-\(phone.name)-tall", phone.wide, phone.tall, corner: 24, background: Look.background, LargeView(shown: shown).padding(16))
        }
        draw("\(when)-lock-wide", 172, 76, corner: 0, background: .black, RectangleView(shown: shown).foregroundColor(.white))
        draw("\(when)-lock-round", 76, 76, corner: 0, background: .black, CircleView(shown: shown).foregroundColor(.white))
    }
    draw("empty-small", 170, 170, corner: 24, background: Look.background, EmptyGameView().padding(16))
    draw("example-tall", 364, 382, corner: 24, background: Look.background, LargeView(shown: Shown(snapshot: .example, entry: Snapshot.example.entries[0])).padding(16))
}
