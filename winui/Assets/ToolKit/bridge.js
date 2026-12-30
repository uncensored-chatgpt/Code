// Put into every self-made tool when it runs in the app: window.tool, and the way to call run().
(() => {
  if (window !== window.top || window.inMiniTools) return;
  window.inMiniTools = true;
  const app = window.chrome.webview, waiting = new Map();
  let count = 0;
  const read = blob => new Promise((ok, no) => { const r = new FileReader(); r.onload = () => ok(r.result); r.onerror = () => no(new Error('The picture could not be read.')); r.readAsDataURL(blob); });
  const picture = async p => {
    if (!p) return '';
    if (p instanceof HTMLCanvasElement) return p.toDataURL('image/png');
    if (p instanceof HTMLImageElement) p = p.src;
    if (p instanceof Blob) return read(p);
    p = String(p);
    return p.startsWith('data:') ? p : read(await (await fetch(p)).blob());
  };
  const tidy = async r => {
    if (r === null || r === undefined) return { text: '', image: '' };
    if (typeof r !== 'object') return { text: String(r), image: '' };
    if (r instanceof HTMLCanvasElement || r instanceof HTMLImageElement || r instanceof Blob) return { text: '', image: await picture(r) };
    if (r.error) throw new Error(String(r.error));
    return { text: r.text === null || r.text === undefined ? '' : typeof r.text === 'object' ? JSON.stringify(r.text, null, 2) : String(r.text), image: await picture(r.image) };
  };
  const send = async (text, image, look) => {
    const id = ++count, shown = await picture(image);
    return new Promise((ok, no) => { waiting.set(id, { ok, no }); app.postMessage({ ask: id, text: String(text ?? ''), image: shown, look }); });
  };
  window.tool = {
    ask: (text, image) => send(text, image, false),
    analyze: async (image, question) => { if (!image) throw new Error('Please add a picture.'); return send(question, image, true); },
    result: async r => app.postMessage({ result: await tidy(r) }),
  };
  app.addEventListener('message', async e => {
    const m = e.data;
    if (m.answer) {
      const w = waiting.get(m.answer);
      waiting.delete(m.answer);
      if (w) m.error ? w.no(new Error(m.error)) : w.ok(m.text);
    } else if (m.go) {
      try {
        for (let i = 0; i < 50 && typeof window.run !== 'function'; i++) await new Promise(r => setTimeout(r, 100));
        if (typeof window.run !== 'function') throw new Error('tool.html has no function named run.');
        app.postMessage({ done: true, result: await tidy(await window.run({ text: m.text || '', image: m.image || null })) });
      } catch (x) {
        app.postMessage({ done: true, error: String((x && x.message) || x || 'The tool stopped.') });
      }
    }
  });
})();
