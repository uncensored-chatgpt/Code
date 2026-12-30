"""Draws the app's Lottie animations (winui/Assets/Motion/*.json) in our own style. Run it again after a change.
All 200 x 200, 60 pictures a second. Pink is for what matters, grey for what it sits on."""
import json, math, os
OUT = os.path.join(os.path.dirname(__file__), '..', 'winui', 'Assets', 'Motion')
PINK, ROSE, WHITE, GREY, DARK = [1, .22, .376, 1], [1, .6, .69, 1], [1, 1, 1, 1], [.27, .27, .3, 1], [.12, .12, .13, 1]

def still(v): return {'a': 0, 'k': v}
def move(*keys):
    """(frame, value[, ease]) ...; ease: 'out' (default) lands softly, 'in' starts softly, 'both', 'line'"""
    E = {'out': ((.2, 0), (.2, 1)), 'in': ((.5, 0), (.9, .6)), 'both': ((.45, 0), (.55, 1)), 'line': ((.33, .33), (.67, .67))}
    out = []
    for n, k in enumerate(keys):
        v = k[1] if isinstance(k[1], list) else [k[1]]
        f = {'t': k[0], 's': v}
        if n < len(keys) - 1:
            (ox, oy), (ix, iy) = E[keys[n + 1][2] if len(keys[n + 1]) > 2 else 'out']
            f['o'], f['i'] = {'x': [ox] * len(v), 'y': [oy] * len(v)}, {'x': [ix] * len(v), 'y': [iy] * len(v)}
        out.append(f)
    return {'a': 1, 'k': out}
def anim(v): return v if isinstance(v, dict) else still(v)
def fill(c, o=100): return {'ty': 'fl', 'c': still(c), 'o': anim(o), 'r': 1}
def line(c, w, o=100): return {'ty': 'st', 'c': still(c), 'o': anim(o), 'w': anim(w), 'lc': 2, 'lj': 2}
def circle(d, at=(0, 0)): return {'ty': 'el', 'p': still(list(at)), 's': still([d, d]), 'd': 1}
def box(w, h, r, at=(0, 0)): return {'ty': 'rc', 'p': still(list(at)), 's': still([w, h]), 'r': still(r), 'd': 1}
def path(points, closed=False): return {'ty': 'sh', 'ks': still({'i': [[0, 0]] * len(points), 'o': [[0, 0]] * len(points), 'v': [list(p) for p in points], 'c': closed})}
def arc(r, a, b):
    """an open arc in degrees, 0 = right, clockwise"""
    n = max(1, math.ceil(abs(b - a) / 90)); st = math.radians((b - a) / n); k = 4 / 3 * math.tan(st / 4) * r
    v, i, o = [], [], []
    for x in range(n + 1):
        t = math.radians(a) + st * x; c, s = math.cos(t), math.sin(t)
        v.append([r * c, r * s]); i.append([k * s, -k * c] if x else [0, 0]); o.append([-k * s, k * c] if x < n else [0, 0])
    return {'ty': 'sh', 'ks': still({'i': i, 'o': o, 'v': v, 'c': False})}
def draw(start=0, end=100, offset=0): return {'ty': 'tm', 's': anim(start), 'e': anim(end), 'o': anim(offset), 'm': 1}
def group(*items): return {'ty': 'gr', 'it': [*items, {'ty': 'tr', 'p': still([0, 0]), 'a': still([0, 0]), 's': still([100, 100]), 'r': still(0), 'o': still(100)}]}

class Film:
    def __init__(self, name, frames): self.name, self.frames, self.layers = name, frames, []
    def layer(self, *shapes, at=(100, 100), scale=(100, 100), turn=0, seen=100, first=0, last=None):
        """later layers lie on top"""
        pos = at if isinstance(at, dict) else still(list(at) + [0])
        self.layers.insert(0, {'ddd': 0, 'ty': 4, 'nm': f'{len(self.layers)}', 'sr': 1, 'ip': first, 'op': last or self.frames, 'st': 0, 'bm': 0, 'shapes': [group(*s) if isinstance(s, tuple) else group(s) for s in shapes],
            'ks': {'o': anim(seen), 'r': anim(turn), 'p': pos, 'a': still([0, 0, 0]), 's': scale if isinstance(scale, dict) else still(list(scale) + [100])}})
    def save(self):
        for n, l in enumerate(self.layers): l['ind'] = n + 1
        os.makedirs(OUT, exist_ok=True)
        with open(os.path.join(OUT, self.name + '.json'), 'w', newline='\n') as f:
            json.dump({'v': '5.7.0', 'fr': 60, 'ip': 0, 'op': self.frames, 'w': 200, 'h': 200, 'nm': self.name, 'ddd': 0, 'assets': [], 'layers': self.layers}, f, separators=(',', ':'))

BOLT = [(6, -30), (-16, 5), (-1, 5), (-6, 30), (16, -6), (1, -6)]
CHECK = [(-22, 1), (-6, 17), (24, -15)]
def rays(f, start, inner=72, outer=94, count=10, colour=PINK):
    for n in range(count):
        t = 2 * math.pi * n / count - math.pi / 2; a, b = (inner * math.cos(t), inner * math.sin(t)), (outer * math.cos(t), outer * math.sin(t))
        c = colour if n % 2 == 0 else ROSE
        f.layer((path([a, b]), draw(move((start, 0), (start + 24, 100)), move((start, 0), (start + 14, 100))), line(c, 5)), seen=move((start, 0), (start + 1, 100, 'line'), (start + 18, 100, 'line'), (start + 26, 0, 'line')))

# More tokens: a token drops in, turns over, and its other side is a check mark.
f = Film('topup', 110)
f.layer((circle(118), fill(PINK, 16)), scale=move((14, [0, 0, 100]), (34, [118, 118, 100]), (46, [100, 100, 100], 'both')))
drop = dict(at=move((0, [100, 14, 0]), (18, [100, 104, 0], 'in'), (26, [100, 94, 0]), (34, [100, 100, 0], 'both')), seen=move((0, 0), (6, 100, 'line')))
f.layer((circle(92), fill(PINK)), (circle(74), line(ROSE, 4)), **drop, scale=move((36, [100, 100, 100]), (46, [0, 100, 100], 'in'), (47, [0, 100, 100]), (58, [100, 100, 100])))
f.layer((path(BOLT, True), fill(WHITE)), **drop, scale=move((36, [100, 100, 100]), (46, [0, 100, 100], 'in')), last=46)
f.layer((path(CHECK), draw(0, move((54, 0), (72, 100))), line(WHITE, 10)), first=54)
rays(f, 60)
f.layer((circle(128), draw(0, move((20, 0), (58, 100, 'both'))), line(PINK, 5)), turn=-90)
f.save()

# Signed in: the ring closes, the check is drawn.
f = Film('done', 80)
f.layer((circle(120), line(GREY, 8)))
f.layer((circle(120), draw(0, move((0, 0), (30, 100, 'both'))), line(PINK, 8)), turn=-90)
f.layer((circle(104), fill(PINK)), scale=move((24, [0, 0, 100]), (38, [108, 108, 100]), (46, [100, 100, 100], 'both')), first=24)
f.layer((path(CHECK), draw(0, move((36, 0), (52, 100))), line(WHITE, 10)), first=36)
rays(f, 40)
f.save()

# Waiting for the payment: a token turning inside a running ring. Loops.
f = Film('waiting', 120)
f.layer((circle(136), line(GREY, 8)))
f.layer((circle(136), draw(0, 28), line(PINK, 8)), turn=move((0, -90), (120, 270, 'line')))
spin = move((0, [100, 100, 100]), (30, [4, 100, 100], 'in'), (60, [100, 100, 100]), (90, [4, 100, 100], 'in'), (120, [100, 100, 100]))
f.layer((circle(84), fill(PINK)), (circle(68), line(ROSE, 4)), scale=spin)
f.layer((path([(x * .9, y * .9) for x, y in BOLT], True), fill(WHITE)), scale=spin)
f.save()

# Out of tokens: the gauge runs down to nothing and the needle shakes.
f = Film('empty', 100)
f.layer((arc(66, 150, 390), line(GREY, 14)), at=(100, 112))
f.layer((arc(66, 150, 390), draw(0, move((8, 100), (56, 0.1, 'both'))), line(PINK, 14)), at=(100, 112), seen=move((54, 100), (56, 0, 'line')))
f.layer((path([(0, 8), (0, -46)]), line(WHITE, 7)), at=(100, 112), turn=move((8, 120), (56, -120, 'both'), (63, -111), (70, -120), (77, -115), (84, -120)))
f.layer((circle(22), fill(WHITE)), (circle(9), fill(DARK)), at=(100, 112))
f.save()

# The empty chat: a small window where code is being written. Loops.
f = Film('hello', 300)
f.layer((box(150, 108, 14), fill(DARK)), (box(150, 108, 14), line(GREY, 5)))
f.layer((path([(-75, -30), (75, -30)]), line(GREY, 4)))
for n, c in enumerate((PINK, GREY, GREY)): f.layer((circle(8, (-60 + 14 * n, -42)), fill(c)))
at = 20
for (x, y, w), c in zip([(-56, -12, 46), (-40, 8, 70), (-40, 28, 40)], (PINK, WHITE, ROSE)):
    f.layer((path([(x, y), (x + w, y)]), draw(0, move((at, 0), (at + 40, 100, 'both'))), line(c, 8)), seen=move((at, 0), (at + 1, 100, 'line'), (270, 100, 'line'), (290, 0, 'line')))
    at += 48
blink = [(0, 100, 'line')]
for n in range(1, 10): blink += [(n * 30, 100 if n % 2 else 0, 'line'), (n * 30 + 1, 0 if n % 2 else 100, 'line')]
f.layer((path([(18, 22), (18, 34)]), line(PINK, 6)), seen=move(*blink), first=160, last=270)
f.save()

# Thinking: three dots in a wave. Loops.
f = Film('working', 72)
for n in range(3):
    s = n * 9
    f.layer((circle(36), fill((PINK, HOT := [1, .341, .447, 1], ROSE)[n])), at=move((s, [44 + 56 * n, 112, 0]), (s + 16, [44 + 56 * n, 72, 0], 'both'), (s + 32, [44 + 56 * n, 112, 0], 'both'), (72, [44 + 56 * n, 112, 0], 'line')))
f.save()
print('6 animations,', sum(os.path.getsize(os.path.join(OUT, n)) for n in os.listdir(OUT)) // 1024, 'KB together')
