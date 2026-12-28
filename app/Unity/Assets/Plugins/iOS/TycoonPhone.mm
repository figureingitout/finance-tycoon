// Two small things that Unity does not offer: whether the player asked for less motion, and a light knock on a tap.
#import <UIKit/UIKit.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

extern "C" {

int TycoonPhoneReducesMotion(void) {
    return UIAccessibilityIsReduceMotionEnabled() ? 1 : 0;
}

// Called on the main thread. Phones without the hardware, or with vibration turned off, do nothing.
void TycoonPhoneKnock(void) {
    static UIImpactFeedbackGenerator *knock;
    if (!knock) knock = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
    [knock impactOccurredWithIntensity:0.6];
    [knock prepare];
}

}
