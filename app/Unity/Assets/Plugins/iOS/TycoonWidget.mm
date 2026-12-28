// Hands the widget what it shows, through a place in the phone's keychain that only this app and its widget can read.
// The app's signature names that place first (see iphone.yml), so new items land there.
#import <Foundation/Foundation.h>
#import <Security/Security.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

static NSDictionary *TycoonWidgetItem(void) {
    return @{(id)kSecClass: (id)kSecClassGenericPassword, (id)kSecAttrService: @"widget", (id)kSecAttrAccount: @"snapshot"};
}

static void TycoonWidgetReloadAll(void) {
    Class reload = NSClassFromString(@"TycoonWidgetReload");
    SEL now = NSSelectorFromString(@"reload");
    if ([reload respondsToSelector:now]) ((void (*)(id, SEL))[reload methodForSelector:now])(reload, now);
}

extern "C" {

void TycoonWidgetShow(const char *text) {
    NSData *data = [NSData dataWithBytes:text length:strlen(text)];
    NSDictionary *item = TycoonWidgetItem();
    OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)item, (__bridge CFDictionaryRef)@{(id)kSecValueData: data});
    if (status == errSecItemNotFound) {
        NSMutableDictionary *added = [item mutableCopy];
        added[(id)kSecValueData] = data;
        // The widget also draws while the phone is locked.
        added[(id)kSecAttrAccessible] = (id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
        status = SecItemAdd((__bridge CFDictionaryRef)added, NULL);
    }
    if (status != errSecSuccess) NSLog(@"The widget could not be given its numbers (%d).", (int)status);
    TycoonWidgetReloadAll();
}

void TycoonWidgetClear(void) {
    if (SecItemDelete((__bridge CFDictionaryRef)TycoonWidgetItem()) == errSecSuccess) TycoonWidgetReloadAll();
}

}
