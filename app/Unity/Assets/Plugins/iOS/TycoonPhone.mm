// Small things that Unity does not offer: whether the player asked for less motion, a light knock on a tap, how much of
// the screen the keyboard covers, sharing a picture, and the age check.
#import <UIKit/UIKit.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

extern UIViewController *UnityGetGLViewController(void);

// How much of the screen's height the keyboard covers, from 0 to 1. Unity says 0 for a keyboard without its own text line.
static float keyboardPart = 0;

@interface TycoonKeyboard : NSObject
@end

@implementation TycoonKeyboard

+ (void)load {
    NSNotificationCenter *center = NSNotificationCenter.defaultCenter;
    [center addObserver:self selector:@selector(changed:) name:UIKeyboardWillChangeFrameNotification object:nil];
    [center addObserver:self selector:@selector(changed:) name:UIKeyboardDidChangeFrameNotification object:nil];
    [center addObserver:self selector:@selector(hidden:) name:UIKeyboardWillHideNotification object:nil];
}

+ (void)changed:(NSNotification *)note {
    CGRect keyboard = [note.userInfo[UIKeyboardFrameEndUserInfoKey] CGRectValue], screen = UIScreen.mainScreen.bounds;
    CGFloat covered = CGRectGetMaxY(screen) - CGRectGetMinY(keyboard);
    keyboardPart = screen.size.height > 0 && covered > 0 ? (float)MIN(covered / screen.size.height, 1) : 0;
}

+ (void)hidden:(NSNotification *)note {
    keyboardPart = 0;
}

@end

extern "C" {

float TycoonPhoneKeyboardPart(void) {
    return keyboardPart;
}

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

// Opens Apple's sheet with everything a picture can be sent to. Called on the main thread; the picture is a PNG.
void TycoonPhoneShare(const unsigned char *bytes, int length, const char *words) {
    UIImage *picture = [UIImage imageWithData:[NSData dataWithBytes:bytes length:length]];
    UIViewController *app = UnityGetGLViewController();
    if (!picture || !app || app.presentedViewController) return;
    UIActivityViewController *sheet = [[UIActivityViewController alloc] initWithActivityItems:@[picture, [NSString stringWithUTF8String:words]] applicationActivities:nil];
    UIPopoverPresentationController *bubble = sheet.popoverPresentationController;
    if (bubble) {
        CGRect all = app.view.bounds;
        bubble.sourceView = app.view;
        bubble.sourceRect = CGRectMake(CGRectGetMidX(all), CGRectGetMaxY(all) - 80, 1, 1);
    }
    [app presentViewController:sheet animated:YES completion:nil];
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
