// Made by NoFilterGPT Code. Do not change this file.
// It draws a small page to try the tool while you build it. In the Mini-tools page of the app it does nothing.
(() => {
  if (window.inMiniTools) return;
  const picture = r => r instanceof HTMLCanvasElement || r instanceof HTMLImageElement || r instanceof Blob;
  const url = p => p instanceof HTMLCanvasElement ? p.toDataURL('image/png') : p instanceof HTMLImageElement ? p.src : p instanceof Blob ? URL.createObjectURL(p) : p;
  let show = r => console.log('tool.result', r);
  window.tool = {
    ask: async (text, image) => 'This is a test answer. In the app, the AI answers here.' + (image ? ' It also got the picture.' : ''),
    analyze: async (image, question) => 'This is a test description. In the app, Analyze describes the picture here.',
    result: async r => show(r),
  };
  addEventListener('load', async () => {
    let about = {};
    try { about = await (await fetch('tool.json', { cache: 'no-store' })).json(); } catch { }
    const own = about.kind === 'page';       // a page with its own design shows itself
    const box = document.createElement('div');
    box.id = 'try';
    box.style.cssText = 'font:15px "Segoe UI",sans-serif;color:#eee;background:#18181b;border:1px solid #333;border-radius:10px;padding:18px;text-align:left;' + (own ? 'margin:16px;display:none' : 'max-width:640px;margin:24px auto');
    const css = 'display:block;width:100%;box-sizing:border-box;margin:6px 0 14px;padding:9px;border-radius:8px;border:1px solid #444;background:#222;color:#eee;font:inherit';
    const button = 'padding:9px 16px;border-radius:8px;border:0;font:inherit;cursor:pointer;margin-right:8px;';
    box.innerHTML = own ? '<b>Result (this box is only in the test)</b><div id="try-result" style="margin-top:10px;white-space:pre-wrap"></div>' :
      '<b id="try-name" style="font-size:18px"></b><p id="try-about" style="color:#aaa;margin:4px 0 16px"></p>' +
      '<div id="try-words"><label for="try-text">Text</label><textarea id="try-text" rows="3" style="' + css + '"></textarea></div>' +
      '<div id="try-photo" style="margin-bottom:16px"><label for="try-picture">Picture</label><input id="try-picture" type="file" accept="image/*" style="' + css + '">' +
      '<button id="try-sample" style="' + button + 'background:#333;color:#eee">Use a test picture</button><img id="try-shown" alt="" style="max-height:70px;vertical-align:middle"></div>' +
      '<button id="try-run" style="' + button + 'background:#ff3860;color:#fff">Run</button><div id="try-result" style="margin-top:16px;white-space:pre-wrap"></div>';
    if (!own) { document.body.style.background = '#111'; document.body.style.margin = '0'; }
    document.body.append(box);
    const $ = id => document.getElementById(id);
    show = r => {
      box.style.display = 'block';
      const out = $('try-result');
      out.textContent = r === null || r === undefined ? 'run() gave nothing back.' : typeof r !== 'object' ? String(r) : picture(r) ? '' : r.error ? 'Error: ' + r.error : typeof r.text === 'object' && r.text ? JSON.stringify(r.text, null, 2) : r.text ?? '';
      const p = r && typeof r === 'object' && url(picture(r) ? r : r.image);
      if (p) { const i = new Image(); i.id = 'try-made'; i.alt = 'The result'; i.style.cssText = 'display:block;max-width:100%;margin-top:10px'; i.src = p; out.append(i); }
    };
    if (own) return;
    $('try-name').textContent = about.name || 'My tool';
    $('try-about').textContent = about.about || '';
    if (about.input === 'text') $('try-photo').style.display = 'none';
    if (about.input === 'picture') $('try-words').style.display = 'none';
    let image = null;
    const take = data => { image = data; $('try-shown').src = data; };
    $('try-picture').onchange = e => { const f = e.target.files[0]; if (!f) return; const r = new FileReader(); r.onload = () => take(r.result); r.readAsDataURL(f); };
    $('try-sample').onclick = () => {
      const c = document.createElement('canvas'); c.width = 480; c.height = 320; const g = c.getContext('2d');
      const sky = g.createLinearGradient(0, 0, 0, 320); sky.addColorStop(0, '#3b82f6'); sky.addColorStop(1, '#fde68a'); g.fillStyle = sky; g.fillRect(0, 0, 480, 320);
      g.fillStyle = '#facc15'; g.beginPath(); g.arc(370, 80, 38, 0, 7); g.fill();
      g.fillStyle = '#166534'; g.beginPath(); g.moveTo(0, 320); g.lineTo(150, 130); g.lineTo(290, 320); g.fill();
      g.fillStyle = '#dc2626'; g.fillRect(300, 220, 90, 100); g.fillStyle = '#7c2d12'; g.beginPath(); g.moveTo(288, 220); g.lineTo(345, 170); g.lineTo(402, 220); g.fill();
      take(c.toDataURL('image/png'));
    };
    $('try-run').onclick = async () => {
      $('try-result').textContent = 'Working…';
      if (typeof window.run !== 'function') return show({ error: 'tool.html has no function named run.' });
      try { show(await window.run({ text: $('try-text').value, image })); }
      catch (x) { console.error(x); show({ error: (x && x.message) || String(x) }); }
    };
  });
})();
