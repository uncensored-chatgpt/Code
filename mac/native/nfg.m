// What the app needs from macOS and .NET does not offer. Built by build-mac.sh into libnfg.dylib.
#import <AppKit/AppKit.h>
#import <CoreGraphics/CoreGraphics.h>
#import <ImageIO/ImageIO.h>
#import <QuickLookThumbnailing/QuickLookThumbnailing.h>
#import <AVFoundation/AVFoundation.h>
#import <UserNotifications/UserNotifications.h>

#define API __attribute__((visibility("default")))

API int nfg_trash(const char *path) {
    @autoreleasepool {
        NSURL *url = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
        return [NSFileManager.defaultManager trashItemAtURL:url resultingItemURL:nil error:nil] ? 1 : 0;
    }
}

typedef void (*nfg_pressed)(const char *chat);
static nfg_pressed pressed;

@interface NfgNotes : NSObject <UNUserNotificationCenterDelegate>
@end
@implementation NfgNotes
- (void)userNotificationCenter:(UNUserNotificationCenter *)center didReceiveNotificationResponse:(UNNotificationResponse *)response withCompletionHandler:(void (^)(void))done {
    if (pressed && [response.actionIdentifier isEqualToString:UNNotificationDefaultActionIdentifier])
        pressed(response.notification.request.identifier.UTF8String);
    done();
}
@end

// Only a real app bundle has notifications; asked without one, macOS ends the program.
static UNUserNotificationCenter *notes(void) {
    static NfgNotes *listener;
    static dispatch_once_t once;
    if (!NSBundle.mainBundle.bundleIdentifier) return nil;
    dispatch_once(&once, ^{
        listener = [NfgNotes new];
        UNUserNotificationCenter.currentNotificationCenter.delegate = listener;
    });
    return UNUserNotificationCenter.currentNotificationCenter;
}

// macOS asks the user the first time. One notification per chat: the same name takes the place of the last one.
API void nfg_notify(const char *chat, const char *title, const char *text, nfg_pressed open) {
    @autoreleasepool {
        UNUserNotificationCenter *center = notes();
        if (!center) return;
        pressed = open;
        UNMutableNotificationContent *what = [UNMutableNotificationContent new];
        what.title = [NSString stringWithUTF8String:title] ?: @"";
        what.body = [NSString stringWithUTF8String:text] ?: @"";
        what.sound = UNNotificationSound.defaultSound;
        UNNotificationRequest *request = [UNNotificationRequest requestWithIdentifier:[NSString stringWithUTF8String:chat] ?: @"chat" content:what trigger:nil];
        [center requestAuthorizationWithOptions:UNAuthorizationOptionAlert | UNAuthorizationOptionSound completionHandler:^(BOOL granted, NSError *error) {
            if (granted) [center addNotificationRequest:request withCompletionHandler:nil];
        }];
        dispatch_async(dispatch_get_main_queue(), ^{ [NSApp requestUserAttention:NSInformationalRequest]; });
    }
}

API void nfg_notify_clear(void) {
    @autoreleasepool { [notes() removeAllDeliveredNotifications]; }
}

API int nfg_active(void) { return NSApp.active ? 1 : 0; }

typedef struct { uint32_t id; int32_t pid, width, height; char title[256]; } nfg_window;

// The ordinary windows of these processes that are on the screen, front one first.
API int nfg_windows(const int *pids, int count, nfg_window *out, int room) {
    @autoreleasepool {
        NSArray *list = CFBridgingRelease(CGWindowListCopyWindowInfo(kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID));
        int n = 0;
        for (NSDictionary *w in list) {
            int pid = [w[(id)kCGWindowOwnerPID] intValue], ours = 0;
            for (int i = 0; i < count; i++) ours |= pids[i] == pid;
            CGRect r = CGRectZero;
            if (!ours || n >= room || [w[(id)kCGWindowLayer] intValue] != 0 || [w[(id)kCGWindowAlpha] doubleValue] <= 0
                || !CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)w[(id)kCGWindowBounds], &r) || r.size.width < 40 || r.size.height < 40)
                continue;
            nfg_window *o = &out[n++];
            memset(o, 0, sizeof *o);
            o->id = [w[(id)kCGWindowNumber] unsignedIntValue];
            o->pid = pid;
            o->width = (int)r.size.width;
            o->height = (int)r.size.height;
            NSString *title = w[(id)kCGWindowName];
            if (title) strlcpy(o->title, title.UTF8String ?: "", sizeof o->title);
        }
        return n;
    }
}

// Pictures of other programs' windows need the user's permission on a Mac. Asking shows Apple's own window, once.
API int nfg_may_look(int ask) {
    if (CGPreflightScreenCaptureAccess()) return 1;
    return ask ? CGRequestScreenCaptureAccess() : 0;
}

// Size of a picture file, and whether all of it is one single colour. -1 = not a picture.
API int nfg_one_colour(const char *path, int points, int *width, int *height) {      // points = how wide the window is; a Retina picture has twice as many dots
    @autoreleasepool {
        NSURL *url = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
        CGImageSourceRef source = CGImageSourceCreateWithURL((__bridge CFURLRef)url, NULL);
        CGImageRef image = source ? CGImageSourceCreateImageAtIndex(source, 0, NULL) : NULL;
        if (source) CFRelease(source);
        if (!image) return -1;
        size_t w = CGImageGetWidth(image), h = CGImageGetHeight(image);
        *width = (int)w;
        *height = (int)h;
        uint32_t *px = calloc(w * h, 4);
        CGColorSpaceRef rgb = CGColorSpaceCreateDeviceRGB();
        CGContextRef ctx = px ? CGBitmapContextCreate(px, w, h, 8, w * 4, rgb, (uint32_t)kCGImageAlphaPremultipliedLast) : NULL;
        CGColorSpaceRelease(rgb);
        int same = -1;
        if (ctx) {
            CGContextDrawImage(ctx, CGRectMake(0, 0, w, h), image);
            CGContextRelease(ctx);
            // Without the title bar (top) and the rounded corners (a few pixels at every side).
            size_t scale = points > 0 && w >= (size_t)points * 3 / 2 ? 2 : 1, top = MIN(h / 3, 30 * scale), edge = MIN(MIN(w, h) / 6, 12 * scale);
            uint32_t first = px[(top + 1) * w + edge];
            same = 1;
            for (size_t y = top; same && y + edge < h; y++)
                for (size_t x = edge; x + edge < w; x++)
                    if (px[y * w + x] != first) { same = 0; break; }
        }
        free(px);
        CGImageRelease(image);
        return same;
    }
}

API int nfg_front(void) {
    @autoreleasepool { return NSWorkspace.sharedWorkspace.frontmostApplication.processIdentifier; }
}

API void nfg_give_front(int pid) {
    @autoreleasepool { [[NSRunningApplication runningApplicationWithProcessIdentifier:pid] activateWithOptions:0]; }
}

// The picture Finder shows for a file. Not for the main thread: it waits for it.
API void *nfg_small_picture(const char *path, int size, int *length) {
    @autoreleasepool {
        *length = 0;
        QLThumbnailGenerationRequest *ask = [[QLThumbnailGenerationRequest alloc] initWithFileAtURL:[NSURL fileURLWithPath:[NSString stringWithUTF8String:path]]
            size:CGSizeMake(size, size) scale:1 representationTypes:QLThumbnailGenerationRequestRepresentationTypeThumbnail];
        __block NSData *png = nil;
        dispatch_semaphore_t done = dispatch_semaphore_create(0);
        [QLThumbnailGenerator.sharedGenerator generateBestRepresentationForRequest:ask completionHandler:^(QLThumbnailRepresentation *t, NSError *e) {
            if (t.CGImage) png = [[[NSBitmapImageRep alloc] initWithCGImage:t.CGImage] representationUsingType:NSBitmapImageFileTypePNG properties:@{}];
            dispatch_semaphore_signal(done);
        }];
        if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 10 * NSEC_PER_SEC)) != 0 || png.length == 0) return NULL;
        void *copy = malloc(png.length);
        memcpy(copy, png.bytes, png.length);
        *length = (int)png.length;
        return copy;
    }
}
// Any picture macOS can read (TIFF, HEIC and so on), as a PNG.
API void *nfg_png(const void *data, int size, int *length) {
    @autoreleasepool {
        *length = 0;
        NSBitmapImageRep *rep = [NSBitmapImageRep imageRepWithData:[NSData dataWithBytes:data length:size]];
        NSData *png = [rep representationUsingType:NSBitmapImageFileTypePNG properties:@{}];
        if (png.length == 0) return NULL;
        void *copy = malloc(png.length);
        memcpy(copy, png.bytes, png.length);
        *length = (int)png.length;
        return copy;
    }
}

// Puts a PNG on the clipboard, also as TIFF for the programs that only take that.
API int nfg_copy_picture(const void *data, int size) {
    @autoreleasepool {
        NSData *png = [NSData dataWithBytes:data length:size];
        NSBitmapImageRep *rep = [NSBitmapImageRep imageRepWithData:png];
        if (!rep) return 0;
        NSPasteboard *board = NSPasteboard.generalPasteboard;
        [board declareTypes:@[NSPasteboardTypePNG, NSPasteboardTypeTIFF] owner:nil];
        return [board setData:png forType:NSPasteboardTypePNG] && [board setData:rep.TIFFRepresentation forType:NSPasteboardTypeTIFF];
    }
}
API void nfg_free(void *data) { free(data); }

// The microphone for speaking a message: one recording at a time, a WAV of 16 kHz mono, as on Windows.
static AVAudioRecorder *recorder;
API int nfg_mic_allowed(void) {     // 1 yes, 0 not asked yet, 2 no
    switch ([AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeAudio]) {
        case AVAuthorizationStatusAuthorized: return 1;
        case AVAuthorizationStatusNotDetermined: return 0;
        default: return 2;
    }
}
API void nfg_mic_ask(void) {
    [AVCaptureDevice requestAccessForMediaType:AVMediaTypeAudio completionHandler:^(BOOL granted) { }];
}
API int nfg_record_start(const char *path) {
    NSDictionary *how = @{ AVFormatIDKey: @(kAudioFormatLinearPCM), AVSampleRateKey: @16000.0, AVNumberOfChannelsKey: @1,
                           AVLinearPCMBitDepthKey: @16, AVLinearPCMIsFloatKey: @NO, AVLinearPCMIsBigEndianKey: @NO };
    recorder = [[AVAudioRecorder alloc] initWithURL:[NSURL fileURLWithPath:@(path)] settings:how error:nil];
    if (recorder && [recorder record]) return 1;
    recorder = nil;
    return 0;
}
API void nfg_record_stop(void) { [recorder stop]; recorder = nil; }

// ---- the app's own windows. A Mac counts from the bottom of the first screen; here it is always from the top.

static double top(void) { return NSMaxY(NSScreen.screens.firstObject.frame); }

// The Mac's three buttons lie on our own dark bar instead of on a white one above it. Also the menus people expect.
API void nfg_window_look(void *window) {
    @autoreleasepool {
        NSWindow *win = (__bridge NSWindow *)window;
        win.appearance = [NSAppearance appearanceNamed:NSAppearanceNameDarkAqua];
        win.titlebarAppearsTransparent = YES;
        win.titleVisibility = NSWindowTitleHidden;
        win.backgroundColor = [NSColor colorWithSRGBRed:0x11 / 255.0 green:0x11 / 255.0 blue:0x11 / 255.0 alpha:1];
        win.styleMask |= NSWindowStyleMaskFullSizeContentView;
        win.collectionBehavior |= NSWindowCollectionBehaviorFullScreenPrimary;
        // An empty tool bar makes the bar as high as ours, which puts the three buttons in its middle.
        if (!win.toolbar) {
            win.toolbar = [[NSToolbar alloc] initWithIdentifier:@"top"];
            win.toolbarStyle = NSWindowToolbarStyleUnified;
            win.titlebarSeparatorStyle = NSTitlebarSeparatorStyleNone;
        }
        NSMenu *bar = NSApp.mainMenu, *app = bar.itemArray.firstObject.submenu;
        if (!app || NSApp.windowsMenu) return;
        while (bar.numberOfItems > 1) [bar removeItemAtIndex:1];       // Uno's own "File" has nothing but another Quit
        NSString *name = @"NoFilterGPT Code";
        NSProcessInfo.processInfo.processName = name;
        app.title = bar.itemArray.firstObject.title = name;
        NSInteger at = 0;
        [app insertItemWithTitle:[@"About " stringByAppendingString:name] action:@selector(orderFrontStandardAboutPanel:) keyEquivalent:@"" atIndex:at++];
        [app insertItem:NSMenuItem.separatorItem atIndex:at++];
        [app insertItemWithTitle:[@"Hide " stringByAppendingString:name] action:@selector(hide:) keyEquivalent:@"h" atIndex:at++];
        [app insertItemWithTitle:@"Hide Others" action:@selector(hideOtherApplications:) keyEquivalent:@"h" atIndex:at].keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagOption;
        at++;
        [app insertItemWithTitle:@"Show All" action:@selector(unhideAllApplications:) keyEquivalent:@"" atIndex:at++];
        [app insertItem:NSMenuItem.separatorItem atIndex:at++];
        for (NSMenuItem *i in app.itemArray) if ([i.keyEquivalent isEqualToString:@"q"]) i.title = [@"Quit " stringByAppendingString:name];
        NSMenu *windows = [[NSMenu alloc] initWithTitle:@"Window"];
        [windows addItemWithTitle:@"Minimize" action:@selector(performMiniaturize:) keyEquivalent:@"m"];
        [windows addItemWithTitle:@"Zoom" action:@selector(performZoom:) keyEquivalent:@""];
        [windows addItemWithTitle:@"Enter Full Screen" action:@selector(toggleFullScreen:) keyEquivalent:@"f"].keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagControl;
        [windows addItemWithTitle:@"Close" action:@selector(performClose:) keyEquivalent:@"w"];
        NSMenuItem *item = [NSMenuItem new];
        item.submenu = windows;
        [bar addItem:item];
        NSApp.windowsMenu = windows;
    }
}

// Called while the mouse button goes down on our bar.
API void nfg_window_drag(void *window) {
    @autoreleasepool {
        NSWindow *win = (__bridge NSWindow *)window;
        NSEvent *e = NSApp.currentEvent;
        if (e.type != NSEventTypeLeftMouseDown || e.window != win) return;
        if (e.clickCount == 2) { [win performZoom:nil]; return; }
        [win performWindowDragWithEvent:e];
        // The window moves from here on and the app never hears that the button came up again.
        NSEvent *up = [NSEvent mouseEventWithType:NSEventTypeLeftMouseUp location:e.locationInWindow modifierFlags:0 timestamp:e.timestamp
            windowNumber:win.windowNumber context:nil eventNumber:e.eventNumber clickCount:1 pressure:0];
        dispatch_async(dispatch_get_main_queue(), ^{ [win sendEvent:up]; });
    }
}

API void nfg_window_place(void *window, double w, double h, double minW, double minH) {
    @autoreleasepool {
        NSWindow *win = (__bridge NSWindow *)window;
        NSRect room = (win.screen ?: NSScreen.mainScreen).visibleFrame;
        w = MIN(w, room.size.width);
        h = MIN(h, room.size.height);
        win.contentMinSize = NSMakeSize(MIN(minW, room.size.width), MIN(minH, room.size.height));
        [win setFrame:NSMakeRect(NSMidX(room) - w / 2, NSMidY(room) - h / 2, w, h) display:YES];
    }
}

API void nfg_window_where(void *window, double *x, double *y, double *w, double *h) {
    NSRect r = ((__bridge NSWindow *)window).frame;
    *x = r.origin.x;
    *y = top() - NSMaxY(r);
    *w = r.size.width;
    *h = r.size.height;
}

API int nfg_window_put(void *window, double x, double y, double w, double h) {
    @autoreleasepool {
        NSRect r = NSMakeRect(x, top() - y - h, w, h);
        for (NSScreen *s in NSScreen.screens) {
            NSRect seen = NSIntersectionRect(s.visibleFrame, r);
            if (w < 300 || h < 200 || seen.size.width < 200 || seen.size.height < 100) continue;
            [(__bridge NSWindow *)window setFrame:r display:YES];
            return 1;
        }
        return 0;
    }
}

API void nfg_window_front(void *window) {
    @autoreleasepool {
        NSWindow *win = (__bridge NSWindow *)window;
        if (win.miniaturized) [win deminiaturize:nil];
        [win makeKeyAndOrderFront:nil];
        [NSApp activateIgnoringOtherApps:YES];
    }
}
