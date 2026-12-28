// Some US states make apps check how old the player is. Apple knows whether that counts for this player and asks for
// the age range itself. The game only uses the answer to leave out notes to its maker for children under 13. It keeps
// the answer in memory while the app is open, and never saves or sends it.
import DeclaredAgeRange
import UIKit

@objc(TycoonAgeCheck)
public final class TycoonAgeCheck: NSObject {
    private static let child = 13

    /// 0: nothing is known, or the law does not ask. 1: 13 or older. 2: under 13, or not shared where the law asks.
    @objc public private(set) static var answer = 0

    @objc(askIn:) public static func ask(in screen: UIViewController) {
        guard #available(iOS 26.2, *) else { return }
        Task { @MainActor in
            // If Apple cannot tell, there is nothing to go by.
            guard (try? await AgeRangeService.shared.isEligibleForAgeFeatures) == true else { return }
            answer = 2
            guard case .sharing(let range)? = try? await AgeRangeService.shared.requestAgeRange(ageGates: child, 16, 18, in: screen) else { return }
            if let youngest = range.lowerBound, youngest >= child { answer = 1 }
        }
    }
}
