// Small things that Unity does not offer: whether the player asked for less motion, a light knock on a tap, and the age check.
#import <UIKit/UIKit.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

extern UIViewController *UnityGetGLViewController(void);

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

// Apple only offers the age check in Swift, so it is in app/ios/AgeCheck.swift, which the app finds by its name.
void TycoonPhoneAskAge(void) {
    Class check = NSClassFromString(@"TycoonAgeCheck");
    SEL ask = NSSelectorFromString(@"askIn:");
    if ([check respondsToSelector:ask])
        ((void (*)(id, SEL, UIViewController *))[check methodForSelector:ask])(check, ask, UnityGetGLViewController());
}

// 0: nothing is known, or the law does not ask. 1: 13 or older. 2: under 13, or not shared where the law asks.
int TycoonPhoneAge(void) {
    static Class check = NSClassFromString(@"TycoonAgeCheck");
    SEL answer = NSSelectorFromString(@"answer");
    return [check respondsToSelector:answer] ? (int)((NSInteger (*)(id, SEL))[check methodForSelector:answer])(check, answer) : 0;
}

}
