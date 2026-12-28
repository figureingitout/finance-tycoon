// Tells the phone that the widget has something new to show. Apple only offers this in Swift, and the rest of the app
// finds this class by its name (see TycoonWidget.mm), so the app also works without a widget.
import Foundation
import WidgetKit

@objc(TycoonWidgetReload)
public final class TycoonWidgetReload: NSObject {
    @objc public static func reload() {
        WidgetCenter.shared.reloadAllTimelines()
    }
}
