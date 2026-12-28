// Notifications that the phone itself keeps and shows at their time. Nothing goes over the internet.
#import <UIKit/UIKit.h>
#import <UserNotifications/UserNotifications.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

static int permission = 0; // 0 not asked, 1 denied, 2 allowed
static NSString *opened = nil; // What a tapped notification opens, until the game takes it.

@interface TycoonNotes : NSObject <UNUserNotificationCenterDelegate>
@end

@implementation TycoonNotes

+ (TycoonNotes *)shared {
    static TycoonNotes *notes;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ notes = [TycoonNotes new]; });
    return notes;
}

// The phone hands over the tap that started the app right after launch, long before the game runs. So this listens from the start.
+ (void)load {
    NSNotificationCenter *center = NSNotificationCenter.defaultCenter;
    [center addObserverForName:UIApplicationDidFinishLaunchingNotification object:nil queue:nil usingBlock:^(NSNotification *note) {
        UNUserNotificationCenter.currentNotificationCenter.delegate = [TycoonNotes shared];
        [TycoonNotes look];
    }];
    [center addObserverForName:UIApplicationDidBecomeActiveNotification object:nil queue:nil usingBlock:^(NSNotification *note) { [TycoonNotes look]; }];
}

+ (void)look {
    [UNUserNotificationCenter.currentNotificationCenter getNotificationSettingsWithCompletionHandler:^(UNNotificationSettings *settings) {
        UNAuthorizationStatus status = settings.authorizationStatus;
        int found = status == UNAuthorizationStatusNotDetermined ? 0 : status == UNAuthorizationStatusDenied ? 1 : 2;
        dispatch_async(dispatch_get_main_queue(), ^{ permission = found; });
    }];
}

- (void)userNotificationCenter:(UNUserNotificationCenter *)center didReceiveNotificationResponse:(UNNotificationResponse *)response withCompletionHandler:(void (^)(void))done {
    NSString *opens = response.notification.request.content.userInfo[@"opens"];
    BOOL tapped = [response.actionIdentifier isEqualToString:UNNotificationDefaultActionIdentifier];
    dispatch_async(dispatch_get_main_queue(), ^{
        if (tapped && [opens isKindOfClass:NSString.class]) opened = opens;
        done();
    });
}

// While the game is open it tells everything itself.
- (void)userNotificationCenter:(UNUserNotificationCenter *)center willPresentNotification:(UNNotification *)notification withCompletionHandler:(void (^)(UNNotificationPresentationOptions))done {
    done(UNNotificationPresentationOptionNone);
}

@end

extern "C" {

// Everything here is called on the main thread.

int TycoonNotesPermission(void) { return permission; }

void TycoonNotesAsk(void) {
    [UNUserNotificationCenter.currentNotificationCenter requestAuthorizationWithOptions:UNAuthorizationOptionAlert | UNAuthorizationOptionSound
                                                                      completionHandler:^(BOOL granted, NSError *error) { [TycoonNotes look]; }];
}

void TycoonNotesOpenSettings(void) {
    NSString *address = UIApplicationOpenSettingsURLString;
    if (@available(iOS 16.0, *)) address = UIApplicationOpenNotificationSettingsURLString;
    [UIApplication.sharedApplication openURL:[NSURL URLWithString:address] options:@{} completionHandler:nil];
}

void TycoonNotesClear(void) {
    UNUserNotificationCenter *center = UNUserNotificationCenter.currentNotificationCenter;
    [center removeAllPendingNotificationRequests];
    [center removeAllDeliveredNotifications];
}

void TycoonNotesAdd(double at, const char *title, const char *text, const char *opens, int quiet) {
    NSTimeInterval wait = at / 1000 - NSDate.date.timeIntervalSince1970;
    if (wait < 1) return;
    UNMutableNotificationContent *content = [UNMutableNotificationContent new];
    content.title = @(title);
    content.body = @(text);
    content.userInfo = @{@"opens": @(opens)};
    content.threadIdentifier = @"game";
    if (quiet) content.interruptionLevel = UNNotificationInterruptionLevelPassive;
    else content.sound = UNNotificationSound.defaultSound;
    UNNotificationRequest *request = [UNNotificationRequest requestWithIdentifier:NSUUID.UUID.UUIDString content:content
                                                                          trigger:[UNTimeIntervalNotificationTrigger triggerWithTimeInterval:wait repeats:NO]];

    // The app is being left, so the phone is asked for the moment this takes.
    UIApplication *app = UIApplication.sharedApplication;
    __block UIBackgroundTaskIdentifier task = [app beginBackgroundTaskWithExpirationHandler:^{
        [app endBackgroundTask:task];
        task = UIBackgroundTaskInvalid;
    }];
    [UNUserNotificationCenter.currentNotificationCenter addNotificationRequest:request withCompletionHandler:^(NSError *error) {
        if (error) NSLog(@"A notification could not be planned: %@", error);
        dispatch_async(dispatch_get_main_queue(), ^{
            if (task != UIBackgroundTaskInvalid) [app endBackgroundTask:task];
            task = UIBackgroundTaskInvalid;
        });
    }];
}

// Unity frees the copy. NULL when nothing was tapped.
char *TycoonNotesTakeOpened(void) {
    if (!opened) return NULL;
    char *copy = strdup(opened.UTF8String);
    opened = nil;
    return copy;
}

}
