// Web pages inside the app, with the Mac's own WebKit. Used by App/Mac/WebMac.cs. Everything runs on the main thread.
#import <AppKit/AppKit.h>
#import <Network/Network.h>
#import <WebKit/WebKit.h>

#define API __attribute__((visibility("default")))

static struct {
    int (*starting)(int, const char *);
    void (*done)(int, int, int, const char *);
    void (*source)(int, const char *);
    void (*message)(int, const char *);
    void (*download)(int, const char *);
    int (*newWindow)(int, const char *);
    void (*result)(int64_t, const char *);
    void (*picture)(int64_t, const void *, int);
} tell;

static NSString *str(const char *s) { return s ? [NSString stringWithUTF8String:s] ?: @"" : @""; }
static const char *utf8(NSString *s) { return s.UTF8String ?: ""; }

// The content controller keeps its message handler alive; through this it does not keep the page alive as well.
@interface NFGEar : NSObject <WKScriptMessageHandler>
@property (nonatomic, weak) id<WKScriptMessageHandler> to;
@end
@implementation NFGEar
- (void)userContentController:(WKUserContentController *)c didReceiveScriptMessage:(WKScriptMessage *)m { [self.to userContentController:c didReceiveScriptMessage:m]; }
@end

// originalSuperView and dispose are what Uno asks of a view that it places in its window (its protocol UNONativeElement).
@interface NFGWeb : WKWebView <WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler>
@property (nonatomic, strong) NSView *originalSuperView;
@property (nonatomic) int number, status;
@property (nonatomic) BOOL browser, closed, waiting;
@property (nonatomic, copy) NSString *first;       // asked for while the rules of offline mode were not in place yet
@end

static NSMutableDictionary<NSNumber *, NFGWeb *> *pages;
static NFGWeb *page(int number) { return pages[@(number)]; }

@implementation NFGWeb

- (void)dispose { [self removeFromSuperview]; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }

// Copy and paste inside the page. A Mac app normally has them through its Edit menu; the rest of this app does its own.
- (BOOL)performKeyEquivalent:(NSEvent *)e {
    NSResponder *at = self.window.firstResponder;
    NSEventModifierFlags held = e.modifierFlags & (NSEventModifierFlagCommand | NSEventModifierFlagShift | NSEventModifierFlagOption | NSEventModifierFlagControl);
    if ((held & ~NSEventModifierFlagShift) == NSEventModifierFlagCommand && [at isKindOfClass:NSView.class] && [(NSView *)at isDescendantOf:self]) {
        NSString *key = e.charactersIgnoringModifiers.lowercaseString;
        BOOL shift = (held & NSEventModifierFlagShift) != 0;
        SEL what = shift ? ([key isEqualToString:@"z"] ? NSSelectorFromString(@"redo:") : NULL)
            : [key isEqualToString:@"c"] ? @selector(copy:) : [key isEqualToString:@"v"] ? @selector(paste:) : [key isEqualToString:@"x"] ? @selector(cut:)
            : [key isEqualToString:@"a"] ? @selector(selectAll:) : [key isEqualToString:@"z"] ? NSSelectorFromString(@"undo:") : NULL;
        if (what && [NSApp sendAction:what to:nil from:self]) return YES;
    }
    return [super performKeyEquivalent:e];
}

- (void)observeValueForKeyPath:(NSString *)path ofObject:(id)object change:(NSDictionary *)change context:(void *)context {
    if (!self.closed) tell.source(self.number, utf8(self.URL.absoluteString ?: @"about:blank"));
}

- (void)userContentController:(WKUserContentController *)c didReceiveScriptMessage:(WKScriptMessage *)m {
    if (!self.closed && [m.body isKindOfClass:NSString.class] && [m.body length] < 20000) tell.message(self.number, utf8(m.body));
}

- (void)webView:(WKWebView *)v decidePolicyForNavigationAction:(WKNavigationAction *)a decisionHandler:(void (^)(WKNavigationActionPolicy))decide {
    NSURL *url = a.request.URL;
    if (self.closed) { decide(WKNavigationActionPolicyCancel); return; }
    if (a.shouldPerformDownload) {
        tell.download(self.number, utf8(url.absoluteString));
        decide(WKNavigationActionPolicyCancel);
        return;
    }
    NSString *scheme = url.scheme.lowercaseString ?: @"";
    // mailto: and the like open other programs. Never for the agent; for the user's own page only what they clicked.
    if (![@[@"http", @"https", @"about", @"blob", @"data"] containsObject:scheme]) {
        if (!self.browser && a.navigationType == WKNavigationTypeLinkActivated && ![scheme isEqualToString:@"file"]) [NSWorkspace.sharedWorkspace openURL:url];
        decide(WKNavigationActionPolicyCancel);
        return;
    }
    if (a.targetFrame.isMainFrame) {
        // A jump to another place on the same page loads nothing, so WebKit never says that it ended.
        NSString *from = [v.URL.absoluteString componentsSeparatedByString:@"#"].firstObject, *to = [url.absoluteString componentsSeparatedByString:@"#"].firstObject;
        if (url.fragment && a.navigationType != WKNavigationTypeReload && [a.request.HTTPMethod isEqualToString:@"GET"] && [from isEqualToString:to]) {
            BOOL go = tell.starting(self.number, utf8(url.absoluteString)) != 0;
            decide(go ? WKNavigationActionPolicyAllow : WKNavigationActionPolicyCancel);
            if (!self.closed) tell.done(self.number, go, self.status, go ? "Unknown" : "OperationCanceled");
            return;
        }
        self.status = 0;
        if (!tell.starting(self.number, utf8(url.absoluteString))) { decide(WKNavigationActionPolicyCancel); return; }
    }
    decide(WKNavigationActionPolicyAllow);
}

- (void)webView:(WKWebView *)v decidePolicyForNavigationResponse:(WKNavigationResponse *)r decisionHandler:(void (^)(WKNavigationResponsePolicy))decide {
    NSHTTPURLResponse *http = [r.response isKindOfClass:NSHTTPURLResponse.class] ? (NSHTTPURLResponse *)r.response : nil;
    BOOL file = !r.canShowMIMEType || [[http valueForHTTPHeaderField:@"Content-Disposition"].lowercaseString hasPrefix:@"attachment"];
    if (r.forMainFrame) self.status = (int)http.statusCode;
    if (file && !self.closed) tell.download(self.number, utf8(r.response.URL.absoluteString));
    decide(file ? WKNavigationResponsePolicyCancel : WKNavigationResponsePolicyAllow);
}

- (void)webView:(WKWebView *)v didFinishNavigation:(WKNavigation *)n { if (!self.closed) tell.done(self.number, 1, self.status, ""); }
- (void)webView:(WKWebView *)v didFailNavigation:(WKNavigation *)n withError:(NSError *)e { [self failed:e]; }
- (void)webView:(WKWebView *)v didFailProvisionalNavigation:(WKNavigation *)n withError:(NSError *)e { [self failed:e]; }
- (void)webViewWebContentProcessDidTerminate:(WKWebView *)v { if (!self.closed) tell.done(self.number, 0, 0, "UnexpectedError"); }

- (void)failed:(NSError *)e {
    if (self.closed) return;
    const char *why = "UnexpectedError";
    NSLog(@"page failed: %@ %ld", e.domain, (long)e.code);
    if ([e.domain isEqualToString:NSURLErrorDomain]) switch (e.code) {
        case NSURLErrorCancelled: why = "Replaced"; break;
        case NSURLErrorCannotFindHost: case NSURLErrorDNSLookupFailed: why = "HostNameNotResolved"; break;
        case NSURLErrorCannotConnectToHost: why = "CannotConnect"; break;
        case NSURLErrorNetworkConnectionLost: why = "ConnectionReset"; break;
        case NSURLErrorNotConnectedToInternet: why = "Disconnected"; break;
        case NSURLErrorTimedOut: why = "Timeout"; break;
        case NSURLErrorHTTPTooManyRedirects: why = "TooManyRedirects"; break;
        case NSURLErrorSecureConnectionFailed: case NSURLErrorServerCertificateUntrusted: case NSURLErrorServerCertificateHasBadDate:
        case NSURLErrorServerCertificateHasUnknownRoot: case NSURLErrorServerCertificateNotYetValid: why = "CertificateIsInvalid"; break;
    } else if ([e.domain isEqualToString:@"WebKitErrorDomain"] && e.code == 102) why = "OperationCanceled";      // stopped by the app itself
    tell.done(self.number, 0, self.status, why);
}

// A site that asks for a name and password does not get one.
- (void)webView:(WKWebView *)v didReceiveAuthenticationChallenge:(NSURLAuthenticationChallenge *)c
        completionHandler:(void (^)(NSURLSessionAuthChallengeDisposition, NSURLCredential *))done {
    if ([c.protectionSpace.authenticationMethod isEqualToString:NSURLAuthenticationMethodServerTrust]) done(NSURLSessionAuthChallengePerformDefaultHandling, nil);
    else done(NSURLSessionAuthChallengeRejectProtectionSpace, nil);
}

- (WKWebView *)webView:(WKWebView *)v createWebViewWithConfiguration:(WKWebViewConfiguration *)c forNavigationAction:(WKNavigationAction *)a windowFeatures:(WKWindowFeatures *)f {
    NSURL *url = a.request.URL;
    if (!self.closed && !tell.newWindow(self.number, utf8(url.absoluteString)) && [url.scheme.lowercaseString hasPrefix:@"http"]) [NSWorkspace.sharedWorkspace openURL:url];
    return nil;
}

- (void)webView:(WKWebView *)v requestMediaCapturePermissionForOrigin:(WKSecurityOrigin *)o initiatedByFrame:(WKFrameInfo *)f type:(WKMediaCaptureType)t decisionHandler:(void (^)(WKPermissionDecision))decide {
    decide(WKPermissionDecisionDeny);
}

// alert(), confirm() and prompt() of the user's own page. In the agent's browser nothing is shown, or it would wait for a click for ever.
- (void)ask:(NSString *)text input:(NSTextField *)input cancel:(BOOL)cancel then:(void (^)(BOOL))then {
    if (self.browser || !self.window) { then(NO); return; }
    NSAlert *box = [NSAlert new];
    box.messageText = text;
    box.accessoryView = input;
    [box addButtonWithTitle:@"OK"];
    if (cancel) [box addButtonWithTitle:@"Cancel"];
    [box beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { then(r == NSAlertFirstButtonReturn); }];
}
- (void)webView:(WKWebView *)v runJavaScriptAlertPanelWithMessage:(NSString *)m initiatedByFrame:(WKFrameInfo *)f completionHandler:(void (^)(void))done {
    [self ask:m input:nil cancel:NO then:^(BOOL ok) { done(); }];
}
- (void)webView:(WKWebView *)v runJavaScriptConfirmPanelWithMessage:(NSString *)m initiatedByFrame:(WKFrameInfo *)f completionHandler:(void (^)(BOOL))done {
    [self ask:m input:nil cancel:YES then:done];
}
- (void)webView:(WKWebView *)v runJavaScriptTextInputPanelWithPrompt:(NSString *)p defaultText:(NSString *)d initiatedByFrame:(WKFrameInfo *)f completionHandler:(void (^)(NSString *))done {
    NSTextField *input = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, 260, 24)];
    input.stringValue = d ?: @"";
    [self ask:p input:input cancel:YES then:^(BOOL ok) { done(ok ? input.stringValue : nil); }];
}
- (void)webView:(WKWebView *)v runOpenPanelWithParameters:(WKOpenPanelParameters *)p initiatedByFrame:(WKFrameInfo *)f completionHandler:(void (^)(NSArray<NSURL *> *))done {
    if (self.browser || !self.window) { done(nil); return; }
    NSOpenPanel *panel = [NSOpenPanel openPanel];
    panel.allowsMultipleSelection = p.allowsMultipleSelection;
    panel.canChooseDirectories = p.allowsDirectories;
    [panel beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { done(r == NSModalResponseOK ? panel.URLs : nil); }];
}
@end

API void nfg_web_callbacks(void *starting, void *done, void *source, void *message, void *download, void *newWindow, void *result, void *picture) {
    tell.starting = starting;
    tell.done = done;
    tell.source = source;
    tell.message = message;
    tell.download = download;
    tell.newWindow = newWindow;
    tell.result = result;
    tell.picture = picture;
}

static NSView *home(NSWindow *w) { return [w respondsToSelector:NSSelectorFromString(@"renderingView")] ? [w valueForKey:@"renderingView"] : w.contentView; }

// The page goes along when its part of the screen moves to another window. Uno would keep it in the window it was made for.
API void nfg_web_home(int number, void *window) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        NSView *to = home((__bridge NSWindow *)window);
        if (!v || !to || v.originalSuperView == to) return;
        v.originalSuperView = to;
        if (v.superview) [to addSubview:v];
    }
}

// browser = the agent's. Neither kind keeps anything on disk.
API void *nfg_web_new(int number, void *window, int browser, const char *atStart) {
    @autoreleasepool {
        if (!pages) pages = [NSMutableDictionary new];
        WKWebViewConfiguration *c = [WKWebViewConfiguration new];
        c.websiteDataStore = WKWebsiteDataStore.nonPersistentDataStore;
        if (!browser) c.mediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypeNone;
        if (@available(macOS 12.3, *)) c.preferences.elementFullscreenEnabled = YES;
        if (atStart) [c.userContentController addUserScript:[[WKUserScript alloc] initWithSource:str(atStart) injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:NO]];
        NFGWeb *v = [[NFGWeb alloc] initWithFrame:NSMakeRect(0, 0, 800, 600) configuration:c];
        v.number = number;
        v.browser = browser != 0;
        v.navigationDelegate = v;
        v.UIDelegate = v;
        // Some sites turn away a browser that does not say its name.
        v.customUserAgent = @"Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.6 Safari/605.1.15";
        if (@available(macOS 13.3, *)) v.inspectable = !browser;
        [v addObserver:v forKeyPath:@"URL" options:NSKeyValueObservingOptionNew context:NULL];
        NSWindow *w = (__bridge NSWindow *)window;
        v.originalSuperView = home(w);
        pages[@(number)] = v;
        return (__bridge void *)v;
    }
}

API int nfg_web_proxy(int number, const char *host, const char *port, const char *name, const char *password) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (@available(macOS 14.0, *)) {
            if (!v) return 0;
            nw_proxy_config_t proxy = nw_proxy_config_create_http_connect(nw_endpoint_create_host(host, port), nil);
            if (!proxy) return 0;
            if (name && *name) nw_proxy_config_set_username_and_password(proxy, name, password);
            nw_proxy_config_set_failover_allowed(proxy, false);       // a dead proxy must not mean: then directly
            v.configuration.websiteDataStore.proxyConfigurations = @[proxy];
            return 1;
        }
        return 0;
    }
}

// The page reports to the app only once this was asked for.
API void nfg_web_at_start(int number, const char *js) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (!v) return;
        WKUserContentController *c = v.configuration.userContentController;
        NFGEar *ear = [NFGEar new];
        ear.to = v;
        [c removeScriptMessageHandlerForName:@"nfg"];
        [c addScriptMessageHandler:ear name:@"nfg"];
        [c addUserScript:[[WKUserScript alloc] initWithSource:str(js) injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:NO]];
    }
}

// Offline mode: nothing of the page may come from the internet, only from this Mac and its own network. The same places as
// WebRouter.IsPublic and Offline.Near. WebKit's rules know no "or", so every place is one of its own.
API void nfg_web_offline(int number) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (!v) return;
        v.waiting = YES;
        NSMutableArray *rules = [NSMutableArray new];
        for (NSString *scheme in @[@"^https?://", @"^wss?://", @"^ftp://"])
            [rules addObject:@{ @"trigger": @{ @"url-filter": scheme }, @"action": @{ @"type": @"block" } }];
        for (NSString *near in @[@"[^/:.@]+", @"[^/:@]+\\.local", @"[^/:@]+\\.localhost", @"[^/:@]+\\.test", @"\\[::1\\]", @"\\[fe[89ab][0-9a-f:]+\\]", @"\\[f[cd][0-9a-f:]+\\]",
                                 @"0\\.[0-9.]+", @"10\\.[0-9.]+", @"127\\.[0-9.]+", @"192\\.168\\.[0-9.]+", @"169\\.254\\.[0-9.]+",
                                 @"172\\.1[6-9]\\.[0-9.]+", @"172\\.2[0-9]\\.[0-9.]+", @"172\\.3[01]\\.[0-9.]+",
                                 @"100\\.6[4-9]\\.[0-9.]+", @"100\\.[7-9][0-9]\\.[0-9.]+", @"100\\.1[01][0-9]\\.[0-9.]+", @"100\\.12[0-7]\\.[0-9.]+"])
            [rules addObject:@{ @"trigger": @{ @"url-filter": [NSString stringWithFormat:@"^[a-z]+://%@[:/]", near] }, @"action": @{ @"type": @"ignore-previous-rules" } }];
        // http://localhost:80@somewhere.com only looks near.
        [rules addObject:@{ @"trigger": @{ @"url-filter": @"^[a-z]+://[^/?#]*@" }, @"action": @{ @"type": @"block" } }];
        NSString *json = [[NSString alloc] initWithData:[NSJSONSerialization dataWithJSONObject:rules options:0 error:nil] encoding:NSUTF8StringEncoding];
        [WKContentRuleListStore.defaultStore compileContentRuleListForIdentifier:@"nofiltergpt-offline" encodedContentRuleList:json completionHandler:^(WKContentRuleList *list, NSError *error) {
            if (v.closed) return;
            if (!list) {
                // Without the rules the page is not opened at all.
                NSLog(@"offline rules: %@", error);
                tell.done(number, 0, 0, "the page could not be kept offline");
                return;
            }
            [v.configuration.userContentController addContentRuleList:list];
            v.waiting = NO;
            NSURL *to = v.first ? [NSURL URLWithString:v.first] : nil;
            v.first = nil;
            if (to) [v loadRequest:[NSURLRequest requestWithURL:to cachePolicy:NSURLRequestUseProtocolCachePolicy timeoutInterval:60]];
        }];
    }
}

API void nfg_web_go(int number, const char *url) {
    @autoreleasepool {
        if (page(number).waiting) { page(number).first = str(url); return; }
        NSURL *to = [NSURL URLWithString:str(url)];
        if (to) [page(number) loadRequest:[NSURLRequest requestWithURL:to cachePolicy:NSURLRequestUseProtocolCachePolicy timeoutInterval:60]];
    }
}
API void nfg_web_reload(int number) { @autoreleasepool { [page(number) reloadFromOrigin]; } }
API void nfg_web_back(int number) { @autoreleasepool { [page(number) goBack]; } }
API int nfg_web_can_back(int number) { @autoreleasepool { return page(number).canGoBack ? 1 : 0; } }

// Answers with the value as JSON, and with null for an error: just like WebView2.
API void nfg_web_run(int number, int64_t ticket, const char *js) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (!v) { tell.result(ticket, "null"); return; }
        [v evaluateJavaScript:str(js) completionHandler:^(id value, NSError *error) {
            NSString *json = @"null";
            if (value && !error) {
                @try {
                    NSData *data = [NSJSONSerialization dataWithJSONObject:value options:NSJSONWritingFragmentsAllowed error:nil];
                    if (data) json = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding] ?: @"null";
                } @catch (NSException *e) { }       // a date, or a number that is not one
            }
            tell.result(ticket, utf8(json));
        }];
    }
}

API void nfg_web_picture(int number, int64_t ticket) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (!v) { tell.picture(ticket, NULL, 0); return; }
        [v takeSnapshotWithConfiguration:nil completionHandler:^(NSImage *image, NSError *error) {
            CGImageRef cg = [image CGImageForProposedRect:NULL context:nil hints:nil];
            NSData *png = cg ? [[[NSBitmapImageRep alloc] initWithCGImage:cg] representationUsingType:NSBitmapImageFileTypePNG properties:@{}] : nil;
            tell.picture(ticket, png.bytes, (int)png.length);
        }];
    }
}

API void nfg_web_close(int number) {
    @autoreleasepool {
        NFGWeb *v = page(number);
        if (!v) return;
        v.closed = YES;
        [v removeObserver:v forKeyPath:@"URL"];
        [v stopLoading];
        v.navigationDelegate = nil;
        v.UIDelegate = nil;
        [v.configuration.userContentController removeAllScriptMessageHandlers];
        [v removeFromSuperview];
        [pages removeObjectForKey:@(number)];
    }
}
