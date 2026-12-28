// The widget itself: when it changes, and which view fits which size.
import SwiftUI
import WidgetKit

struct Moment: TimelineEntry {
    let date: Date
    let shown: Shown?
}

struct Moments: TimelineProvider {
    private static let example = Moment(date: Date(), shown: Shown(snapshot: .example, entry: Snapshot.example.entries[0]))

    func placeholder(in context: Context) -> Moment { Self.example }

    func getSnapshot(in context: Context, completion: @escaping (Moment) -> Void) {
        completion(all().last { $0.date <= Date() } ?? (context.isPreview ? Self.example : Moment(date: Date(), shown: nil)))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<Moment>) -> Void) {
        // The app asks for a new timeline whenever it is left. The hours after the end are only a safety net.
        let moments = all()
        let last = moments.last?.date ?? Date()
        completion(Timeline(entries: moments.isEmpty ? [Moment(date: Date(), shown: nil)] : moments, policy: .after(max(last, Date()).addingTimeInterval(6 * 3600))))
    }

    private func all() -> [Moment] {
        guard let snapshot = Snapshot.load() else { return [] }
        return snapshot.entries.map { Moment(date: Date(timeIntervalSince1970: $0.at / 1000), shown: Shown(snapshot: snapshot, entry: $0)) }
    }
}

struct NetWorthView: View {
    @Environment(\.widgetFamily) private var family
    let moment: Moment

    var body: some View {
        switch family {
        case .accessoryInline:
            Text(moment.shown.map { "Net worth " + $0.entry.short } ?? "Bricks & Tickers")
        case .accessoryCircular:
            backed { if let shown = moment.shown { CircleView(shown: shown) } else { EmptyGameView(small: true) } }
        case .accessoryRectangular:
            backed { if let shown = moment.shown { RectangleView(shown: shown) } else { EmptyGameView(small: true) } }
        default:
            filled {
                if let shown = moment.shown {
                    if family == .systemSmall { SmallView(shown: shown) } else if family == .systemMedium { MediumView(shown: shown) } else { LargeView(shown: shown) }
                } else { EmptyGameView() }
            }
        }
    }

    // From iOS 17 on, the system sets the margins and wants to know what is background.
    @ViewBuilder private func filled<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        if #available(iOSApplicationExtension 17.0, *) {
            content().containerBackground(for: .widget) { Look.background }
        } else {
            content().padding(16).background(Look.background)
        }
    }

    @ViewBuilder private func backed<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        if #available(iOSApplicationExtension 17.0, *) {
            content().containerBackground(for: .widget) { Color.clear }
        } else {
            content()
        }
    }
}

@main
struct NetWorthWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "NetWorth", provider: Moments()) { NetWorthView(moment: $0) }
            .configurationDisplayName("Net worth")
            .description("Your net worth in the game, how this month goes, and what is coming up.")
            .supportedFamilies([.systemSmall, .systemMedium, .systemLarge, .accessoryRectangular, .accessoryCircular, .accessoryInline])
    }
}
