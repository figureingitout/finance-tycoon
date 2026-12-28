// How the widget looks, in the game's own colors. tools/widget_pictures draws the same views as pictures.
import SwiftUI

enum Look {
    static let background = color(0x16243e)
    static let text = color(0xf5f7fb)
    static let quiet = color(0xb1bfd6)
    static let track = color(0x364d77)
    static let accent = color(0x74b8ff)

    static func color(_ value: Int) -> Color {
        Color(red: Double(value >> 16 & 255) / 255, green: Double(value >> 8 & 255) / 255, blue: Double(value & 255) / 255)
    }
}

/// The parts of a snapshot that one moment needs.
struct Shown {
    let snapshot: Snapshot
    let entry: Snapshot.Entry

    var tone: Color { entry.way > 0 ? Look.color(snapshot.up) : entry.way < 0 ? Look.color(snapshot.down) : Look.quiet }
    var arrow: String { entry.way > 0 ? "▲ " : entry.way < 0 ? "▼ " : "" }
    var change: String { entry.way == 0 ? "No change this month" : arrow + entry.change + " this month" }
    var spokenChange: String { entry.way == 0 ? change : (entry.way > 0 ? "up " : "down ") + entry.change + " this month" }
    var part: Double { min(1, max(0, (snapshot.goalPart ?? 0) / 1000)) }
}

struct WorthLine: Shape {
    let points: [Double]
    var closed = false

    func path(in box: CGRect) -> Path {
        var path = Path()
        guard points.count > 1 else { return path }
        for (index, point) in points.enumerated() {
            let spot = CGPoint(x: box.minX + box.width * CGFloat(index) / CGFloat(points.count - 1), y: box.maxY - box.height * CGFloat(point / 1000))
            if index == 0 { path.move(to: spot) } else { path.addLine(to: spot) }
        }
        if closed {
            path.addLine(to: CGPoint(x: box.maxX, y: box.maxY))
            path.addLine(to: CGPoint(x: box.minX, y: box.maxY))
            path.closeSubpath()
        }
        return path
    }
}

struct Chart: View {
    let shown: Shown

    var body: some View {
        ZStack {
            WorthLine(points: shown.entry.line, closed: true)
                .fill(LinearGradient(colors: [shown.tone.opacity(0.28), shown.tone.opacity(0)], startPoint: .top, endPoint: .bottom))
            WorthLine(points: shown.entry.line).stroke(shown.tone, style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
        }
        .padding(.vertical, 2)
        .accessibilityHidden(true)
    }
}

struct Numbers: View {
    let shown: Shown
    let size: CGFloat

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text("Net worth").font(.system(size: 13)).foregroundColor(Look.quiet)
            Text(shown.entry.worth).font(.system(size: size, weight: .semibold)).monospacedDigit().foregroundColor(Look.text)
            Text(shown.change).font(.system(size: 12, weight: .medium)).monospacedDigit().foregroundColor(shown.tone)
                .accessibilityLabel(shown.spokenChange)
        }
        .lineLimit(1)
        .minimumScaleFactor(0.5)
    }
}

struct GoalBar: View {
    let shown: Shown

    var body: some View {
        if let goal = shown.snapshot.goal {
            VStack(alignment: .leading, spacing: 5) {
                HStack {
                    Text(goal).foregroundColor(Look.quiet)
                    Spacer(minLength: 8)
                    Text("\(Int(shown.part * 100))%").monospacedDigit().foregroundColor(Look.text)
                }
                .font(.system(size: 12)).lineLimit(1).minimumScaleFactor(0.7)
                GeometryReader { box in
                    ZStack(alignment: .leading) {
                        Capsule().fill(Look.track)
                        Capsule().fill(Look.accent).frame(width: max(5, box.size.width * shown.part))
                    }
                }
                .frame(height: 5)
                .accessibilityHidden(true)
            }
        }
    }
}

struct DateLine: View {
    let shown: Shown

    var body: some View {
        Text(shown.entry.date).font(.system(size: 11)).foregroundColor(Look.quiet).lineLimit(1).minimumScaleFactor(0.7)
    }
}

struct SmallView: View {
    let shown: Shown

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Numbers(shown: shown, size: 25).layoutPriority(1) // The line gets what is left.
            Chart(shown: shown)
            DateLine(shown: shown)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}

struct MediumView: View {
    let shown: Shown

    var body: some View {
        VStack(spacing: 10) {
            HStack(alignment: .top, spacing: 16) {
                VStack(alignment: .leading, spacing: 5) {
                    Numbers(shown: shown, size: 27)
                    DateLine(shown: shown)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                Chart(shown: shown).frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            GoalBar(shown: shown)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}

struct LargeView: View {
    let shown: Shown

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .firstTextBaseline) {
                Numbers(shown: shown, size: 32)
                Spacer(minLength: 8)
                DateLine(shown: shown)
            }
            Chart(shown: shown).frame(maxHeight: .infinity)
            GoalBar(shown: shown)
            if !shown.entry.next.isEmpty {
                VStack(alignment: .leading, spacing: 8) {
                    Text("Coming up").font(.system(size: 13, weight: .semibold)).foregroundColor(Look.text)
                    ForEach(Array(shown.entry.next.enumerated()), id: \.offset) { _, item in
                        HStack(alignment: .firstTextBaseline) {
                            Text(item.what).foregroundColor(Look.text)
                            Text(item.when).foregroundColor(Look.quiet)
                            Spacer(minLength: 8)
                            Text(item.amount).monospacedDigit().foregroundColor(Look.text).layoutPriority(1)
                        }
                        .font(.system(size: 13)).lineLimit(1)
                        .accessibilityElement(children: .combine)
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}

/// The lock screen draws these in one color of its own.
struct RectangleView: View {
    let shown: Shown

    var body: some View {
        VStack(alignment: .leading, spacing: 1) {
            Text("Net worth").font(.system(size: 13, weight: .medium)).opacity(0.75)
            Text(shown.entry.worth).font(.system(size: 21, weight: .semibold)).monospacedDigit()
            Text(shown.change).font(.system(size: 13)).monospacedDigit().accessibilityLabel(shown.spokenChange)
        }
        .lineLimit(1)
        .minimumScaleFactor(0.5)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
}

struct CircleView: View {
    let shown: Shown

    var body: some View {
        ZStack {
            Circle().stroke(lineWidth: 5).opacity(0.25)
            if shown.snapshot.goal != nil {
                Circle().trim(from: 0, to: shown.part).stroke(style: StrokeStyle(lineWidth: 5, lineCap: .round)).rotationEffect(.degrees(-90))
            }
            VStack(spacing: 0) {
                Text(shown.entry.short).font(.system(size: 14, weight: .semibold)).monospacedDigit()
                Text(shown.arrow.isEmpty ? "=" : shown.arrow).font(.system(size: 8)).accessibilityHidden(true)
            }
            .lineLimit(1)
            .minimumScaleFactor(0.5)
            .padding(.horizontal, 8)
        }
        .padding(2.5)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Net worth " + shown.entry.short + ", " + shown.spokenChange)
    }
}

struct EmptyGameView: View {
    var small = false

    var body: some View {
        Text(small ? "Open the game" : "Open Bricks & Tickers to see your net worth here.")
            .font(.system(size: small ? 11 : 14)).multilineTextAlignment(.center).foregroundColor(small ? nil : Look.quiet)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
