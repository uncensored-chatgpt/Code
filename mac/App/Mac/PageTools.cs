namespace NoFilterGPT.Code.Web;

// Scripts that do in the page what Chromium's developer tools do on Windows. Tested by Tests/page-tools.html in a real browser.
static class PageTools
{
    // Runs before the page's own scripts: reports uncaught errors, console.error and files that could not be loaded.
    public const string Errors = """
        (() => {
          if (window.__nfgErrors) return; Object.defineProperty(window, '__nfgErrors', { value: 1 });
          const post = (on, what) => { try { const m = JSON.stringify({ on, what }); if (window.webkit && webkit.messageHandlers && webkit.messageHandlers.nfg) webkit.messageHandlers.nfg.postMessage(m); else if (window.chrome && chrome.webview) chrome.webview.postMessage(m); } catch {} };
          const thrown = (e, url, line) => post('Runtime.exceptionThrown', { exceptionDetails: { text: String(e && e.message || e), url: url || '', lineNumber: Math.max(0, (line || 1) - 1), exception: { description: e && e.name && e.message !== undefined ? e.name + ': ' + e.message : String(e) } } });
          const missing = (url, why) => post('Log.entryAdded', { entry: { level: 'error', text: 'Failed to load resource: ' + why, url } });
          addEventListener('error', e => {
            const t = e.target;
            if (t && t !== window && t.tagName) { const url = t.currentSrc || t.src || t.href || ''; if (url) missing(url, 'the file could not be loaded'); }
            else thrown(e.error || e.message, e.filename, e.lineno);
          }, true);
          addEventListener('unhandledrejection', e => thrown(e.reason && e.reason.message !== undefined ? e.reason : 'Uncaught (in promise) ' + String(e.reason), '', 0));
          const say = v => { if (v instanceof Error) return v.name + ': ' + v.message; if (typeof v === 'object' && v) { try { return JSON.stringify(v).slice(0, 400); } catch { return String(v); } } return String(v); };
          const old = console.error; console.error = function (...a) { post('Runtime.consoleAPICalled', { type: 'error', args: a.map(v => ({ value: say(v) })) }); return old.apply(this, a); };
          const go = window.fetch; if (go) window.fetch = function (...a) { return go.apply(this, a).then(r => { if (r.status >= 400) missing(r.url, 'the server responded with a status of ' + r.status + (r.statusText ? ' (' + r.statusText + ')' : '')); return r; }); };
        })();
        """;

    const string Find = """
        const at = (x, y) => { let d = document, e = d.elementFromPoint(x, y);
          for (let i = 0; e && i < 9; i++) {
            if (e.shadowRoot) { const n = e.shadowRoot.elementFromPoint(x, y); if (n && n !== e) { e = n; continue; } }
            if (e.tagName === 'IFRAME') { try { const r = e.getBoundingClientRect(), c = e.contentDocument, n = c && c.elementFromPoint(x - r.x, y - r.y); if (n) { x -= r.x; y -= r.y; d = c; e = n; continue; } } catch {} }
            break; }
          return { e: e || d.documentElement, x, y, w: d.defaultView || window }; };
        """;

    public const string Mouse = "(p => {" + Find + """
          const { e, x, y, w } = at(p.x, p.y), S = window.__nfgMouse || (window.__nfgMouse = {});
          const fire = (kind, buttons) => {
            const o = { bubbles: true, cancelable: true, composed: true, view: w, detail: /^(click|mousedown|mouseup)$/.test(kind) ? 1 : 0, clientX: x, clientY: y, screenX: x, screenY: y, button: /^pointer(move|over)$/.test(kind) ? -1 : 0, buttons };
            return e.dispatchEvent(kind.startsWith('pointer') ? new w.PointerEvent(kind, { ...o, pointerId: 1, pointerType: 'mouse', isPrimary: true, width: 1, height: 1 }) : new w.MouseEvent(kind, o)); };
          if (p.type === 'mouseMoved') { if (S.over !== e) { fire('pointerover', 0); fire('mouseover', 0); S.over = e; } fire('pointermove', 0); fire('mousemove', 0); }
          else if (p.type === 'mousePressed') {
            S.down = e; fire('pointerdown', 1);
            if (fire('mousedown', 1)) {
              const f = e.closest && e.closest('a[href],button,input,select,textarea,[tabindex],[contenteditable=""],[contenteditable=true],label');
              if (f && f.tagName !== 'LABEL') f.focus({ preventScroll: true }); else if (!f && e.ownerDocument.activeElement) e.ownerDocument.activeElement.blur(); } }
          else if (p.type === 'mouseReleased') {
            fire('pointerup', 0); fire('mouseup', 0);
            const d = S.down; S.down = null;
            if (d && (d === e || d.contains(e) || e.contains(d))) fire('click', 0); }
        })
        """;

    const string Active = """
        const active = () => { let d = document, e = d.activeElement;
          for (let i = 0; e && i < 9; i++) {
            if (e.shadowRoot && e.shadowRoot.activeElement) e = e.shadowRoot.activeElement;
            else if (e.tagName === 'IFRAME') { try { const c = e.contentDocument; if (!c) break; d = c; e = c.activeElement; } catch { break; } }
            else break; }
          return e || d.body || d.documentElement; };
        const field = e => e.isContentEditable || e.tagName === 'TEXTAREA' || e.tagName === 'INPUT' && !/^(button|checkbox|radio|submit|reset|range|color|file|image|hidden)$/.test(e.type);
        const put = (e, t) => { const d = e.ownerDocument, w = d.defaultView; if (!field(e) || e.disabled || e.readOnly) return;
          if (d.execCommand && d.execCommand('insertText', false, t)) return;
          if (e.isContentEditable) e.textContent += t;
          else Object.getOwnPropertyDescriptor((e.tagName === 'TEXTAREA' ? w.HTMLTextAreaElement : w.HTMLInputElement).prototype, 'value').set.call(e, e.value + t);
          e.dispatchEvent(new w.InputEvent('input', { bubbles: true, data: t, inputType: 'insertText' })); };
        """;

    public const string Insert = "(p => {" + Active + " put(active(), p.text); })";

    public const string Key = "(p => {" + Active + """
          const e = active(), d = e.ownerDocument, w = d.defaultView, vk = p.windowsVirtualKeyCode || 0;
          const tell = n => e.dispatchEvent(new w.Event(n, { bubbles: true }));
          const fire = (kind, code) => {
            const k = new w.KeyboardEvent(kind, { bubbles: true, cancelable: true, composed: true, view: w, key: p.key, code: p.code });
            for (const [n, v] of [['keyCode', code], ['which', code], ['charCode', kind === 'keypress' ? code : 0]]) Object.defineProperty(k, n, { get: () => v });
            return e.dispatchEvent(k); };
          if (p.type === 'keyUp') { fire('keyup', vk); if (p.key === ' ' && e.matches('button,input[type=button],input[type=submit],input[type=checkbox],input[type=radio]')) e.click(); return; }
          if (!fire('keydown', vk)) return;
          if (p.text && !fire('keypress', p.text.charCodeAt(0))) return;
          if (p.key === 'Enter') {
            if (e.matches('a[href],button,summary,input[type=button],input[type=submit],input[type=reset]')) e.click();
            else if (e.tagName === 'TEXTAREA' || e.isContentEditable) put(e, '\n');
            else if (e.tagName === 'INPUT') { tell('change'); if (e.form) { const b = e.form.querySelector('[type=submit],button:not([type])'); if (b) b.click(); else e.form.requestSubmit(); } } }
          else if (p.key === 'Backspace') { if (field(e)) d.execCommand('delete'); }
          else if (p.key === 'Tab') { const all = [...d.querySelectorAll('a[href],button,input:not([type=hidden]),select,textarea,[tabindex]:not([tabindex="-1"])')].filter(x => !x.disabled && x.getClientRects().length); if (all.length) all[(all.indexOf(e) + 1) % all.length].focus(); }
          else if (/^Arrow/.test(p.key) && e.tagName === 'INPUT' && e.type === 'range') { if (/Right|Up/.test(p.key)) e.stepUp(); else e.stepDown(); tell('input'); tell('change'); }
          else if (/^Arrow(Up|Down)$/.test(p.key) && e.tagName === 'SELECT') { e.selectedIndex = Math.min(e.options.length - 1, Math.max(0, e.selectedIndex + (p.key === 'ArrowDown' ? 1 : -1))); tell('input'); tell('change'); }
          else if (p.text && p.text.length === 1 && field(e)) put(e, p.text);
          else if (p.text === ' ' && e.tagName !== 'BUTTON' && e.tagName !== 'INPUT') w.scrollBy(0, w.innerHeight * 0.9);
          else if (/^Arrow(Up|Down)$/.test(p.key) && !field(e)) w.scrollBy(0, p.key === 'ArrowDown' ? 40 : -40);
        })
        """;

    // A page opened through proxies must not find out the own address over WebRTC.
    public const string NoWebRtc = "for (const n of ['RTCPeerConnection', 'webkitRTCPeerConnection', 'RTCDataChannel']) try { Object.defineProperty(window, n, { value: undefined, configurable: false, writable: false }); } catch {}";
}
