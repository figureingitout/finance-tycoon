// Reaches the game's iCloud folder. All decisions about which copy to keep are made in C#, in CloudSync.
#import <Foundation/Foundation.h>
#include <stdlib.h>
#include <string.h>

#if !__has_feature(objc_arc)
#error "PhoneBuild.cs must compile this file with -fobjc-arc."
#endif

@interface TycoonCloud : NSObject
@property(atomic, strong) NSURL *folder;
@property(atomic) BOOL gathered;
@property(atomic) int changes;
@property(nonatomic, strong) NSMetadataQuery *query;
@end

@implementation TycoonCloud

+ (TycoonCloud *)shared {
    static TycoonCloud *one;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ one = [TycoonCloud new]; });
    return one;
}

- (void)start {
    NSNotificationCenter *center = NSNotificationCenter.defaultCenter;
    [center addObserver:self selector:@selector(findFolder) name:NSUbiquityIdentityDidChangeNotification object:nil];
    [center addObserver:self selector:@selector(queryMoved:) name:NSMetadataQueryDidFinishGatheringNotification object:nil];
    [center addObserver:self selector:@selector(queryMoved:) name:NSMetadataQueryDidUpdateNotification object:nil];
    [self findFolder];
}

// Called on the main thread at launch, and again if the player signs in or out.
- (void)findFolder {
    self.folder = nil;
    self.gathered = NO;
    self.changes++;
    [self.query stopQuery];
    self.query = nil;
    // Apple says never to ask for the folder on the main thread, because it can take a while.
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
        NSURL *root = [NSFileManager.defaultManager URLForUbiquityContainerIdentifier:nil];
        if (root == nil) return;
        // Outside "Documents", so the player does not see these working files in the Files app.
        NSURL *folder = [root URLByAppendingPathComponent:@"saves" isDirectory:YES];
        [NSFileManager.defaultManager createDirectoryAtURL:folder withIntermediateDirectories:YES attributes:nil error:nil];
        dispatch_async(dispatch_get_main_queue(), ^{
            self.folder = folder;
            self.query = [NSMetadataQuery new];
            self.query.searchScopes = @[ NSMetadataQueryUbiquitousDataScope ];
            self.query.predicate = [NSPredicate predicateWithFormat:@"%K LIKE '*'", NSMetadataItemFSNameKey];
            [self.query startQuery];
        });
    });
}

- (void)queryMoved:(NSNotification *)note {
    if (note.object != self.query) return;
    [self.query disableUpdates];
    BOOL all = YES;
    for (NSMetadataItem *item in self.query.results) {
        NSString *state = [item valueForAttribute:NSMetadataUbiquitousItemDownloadingStatusKey];
        if ([state isEqualToString:NSMetadataUbiquitousItemDownloadingStatusCurrent]) continue;
        NSURL *url = [item valueForAttribute:NSMetadataItemURLKey];
        NSString *type = [item valueForAttribute:NSMetadataItemContentTypeKey];
        if (url == nil || [type isEqualToString:@"public.folder"]) continue;
        all = NO;
        [NSFileManager.defaultManager startDownloadingUbiquitousItemAtURL:url error:nil];
    }
    [self.query enableUpdates];
    self.gathered = all;
    self.changes++;
}

- (NSURL *)fileNamed:(const char *)name {
    return [self.folder URLByAppendingPathComponent:[NSString stringWithUTF8String:name] isDirectory:NO];
}

@end

extern "C" {

void TycoonCloudStart(void) { [TycoonCloud.shared start]; }

int TycoonCloudReady(void) {
    TycoonCloud *cloud = TycoonCloud.shared;
    return cloud.folder != nil && cloud.gathered ? 1 : 0;
}

int TycoonCloudChanges(void) { return TycoonCloud.shared.changes; }

void TycoonCloudFree(void *memory) { free(memory); }

// File names, one per line. The caller frees the text.
char *TycoonCloudNames(void) {
    @autoreleasepool {
        NSURL *folder = TycoonCloud.shared.folder;
        if (folder == nil) return strdup("");
        NSArray<NSURL *> *files = [NSFileManager.defaultManager contentsOfDirectoryAtURL:folder includingPropertiesForKeys:nil
            options:NSDirectoryEnumerationSkipsHiddenFiles error:nil];
        NSMutableArray<NSString *> *names = [NSMutableArray new];
        for (NSURL *file in files) [names addObject:file.lastPathComponent];
        return strdup([names componentsJoinedByString:@"\n"].UTF8String);
    }
}

// Returns the length, or -1 if the file cannot be read. The caller frees the bytes.
int TycoonCloudRead(const char *name, void **bytes) {
    @autoreleasepool {
        *bytes = NULL;
        TycoonCloud *cloud = TycoonCloud.shared;
        if (cloud.folder == nil) return -1;
        NSURL *url = [cloud fileNamed:name];
        __block NSData *data = nil;
        NSError *error = nil;
        [[[NSFileCoordinator alloc] initWithFilePresenter:nil] coordinateReadingItemAtURL:url options:0 error:&error
            byAccessor:^(NSURL *place) { data = [NSData dataWithContentsOfURL:place]; }];
        if (data == nil || data.length > INT32_MAX) return -1;
        *bytes = malloc(MAX(data.length, (NSUInteger)1));
        if (*bytes == NULL) return -1;
        memcpy(*bytes, data.bytes, data.length);
        return (int)data.length;
    }
}

int TycoonCloudWrite(const char *name, const void *bytes, int length) {
    @autoreleasepool {
        TycoonCloud *cloud = TycoonCloud.shared;
        if (cloud.folder == nil) return 0;
        NSData *data = [NSData dataWithBytes:bytes length:(NSUInteger)length];
        __block BOOL done = NO;
        NSError *error = nil;
        [[[NSFileCoordinator alloc] initWithFilePresenter:nil] coordinateWritingItemAtURL:[cloud fileNamed:name]
            options:NSFileCoordinatorWritingForReplacing error:&error
            byAccessor:^(NSURL *place) { done = [data writeToURL:place options:NSDataWritingAtomic error:nil]; }];
        return done ? 1 : 0;
    }
}

int TycoonCloudDelete(const char *name) {
    @autoreleasepool {
        TycoonCloud *cloud = TycoonCloud.shared;
        if (cloud.folder == nil) return 0;
        NSURL *url = [cloud fileNamed:name];
        if (![NSFileManager.defaultManager fileExistsAtPath:url.path]) return 1;
        __block BOOL done = NO;
        NSError *error = nil;
        [[[NSFileCoordinator alloc] initWithFilePresenter:nil] coordinateWritingItemAtURL:url
            options:NSFileCoordinatorWritingForDeleting error:&error
            byAccessor:^(NSURL *place) { done = [NSFileManager.defaultManager removeItemAtURL:place error:nil]; }];
        return done ? 1 : 0;
    }
}

}
