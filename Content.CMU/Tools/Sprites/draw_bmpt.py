"""Draws a BMPT (T-72 hull; turret with twin 2A42 30 mm cannons and Ataka ATGM containers) as a 160x160,
4-direction RSI, at the size, layering and three-quarter view of RMC14's UPP tank (spptank.rsi), but realistic:
ERA on the glacis and turret front, skirts with ERA and slat armour, a louvred engine deck, an unditching log and
fuel drums, long barrels with perforated muzzle brakes, and weathering (surface noise, dust, exhaust soot).

Parts are drawn in vehicle space (front up) with a height, rotated to each direction, then projected: tops move up
the screen by their height and the sides facing the viewer (screen down) show below them, so a vehicle facing east
shows its right side, one facing south its front. Shading is done in screen space so the light always comes from
the top left.

Usage: python draw_bmpt.py <out.rsi dir> [preview.png] [--style realistic|cmu]
    realistic (default): Russian green, weathered     -> bmpt.rsi
    cmu: the lighter, clean olive of the UPP vehicles -> bmpt_cmu.rsi

The RSI has what the game's tank needs (Content.CMU/Resources/Prototypes/CMU14/Vehicles/BMPT/bmpt.yml): the hull
(bmpt_base), the turret (bmpt_turret, drawn with its ring at the centre of the frame: the prototype moves it
RING_AHEAD px forward), the running tracks cut out of the hull (wheels_0, three frames; wheels_1 wrecked), and the
UPP tank's hardpoint states, empty, since this art draws its weapons and armour into the hull and turret.
"""
import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw

# Frames are S x S. Vehicle-space coordinates are a 128 x 128 design space centred in the frame, so the hull is the
# size of the UPP tank's and the barrels can reach past it into the PAD round it.
S = 160
PAD = (S - 128) // 2
# Parts are rendered on a larger canvas, then the frame is cut from its centre.
C = 192
M = (C - S) // 2
OUTLINE = (22, 24, 17)
SHADOW = (0, 0, 0, 99)

# Russian green.
B2 = (108, 119, 80)
B1 = (98, 108, 72)
B0 = (88, 97, 64)
M0 = (74, 82, 54)
D1 = (58, 64, 43)
D2 = (44, 49, 33)
D3 = (30, 33, 23)
BLACK = (12, 12, 9)
RIM = (70, 40, 36)
STEEL = (78, 78, 72)
STEEL_HI = (112, 112, 104)
STEEL_DARK = (42, 42, 38)
TRACK = (50, 48, 43)
TRACK_LINK = (32, 31, 28)
GLASS = (70, 92, 104)
GLASS_HI = (120, 150, 160)
LOG = (100, 78, 52)
DRUM = (70, 76, 52)
DUST = (128, 114, 86)
NET = (86, 84, 58)

# Styles. "realistic" (the default) is the Russian green above, weathered: dust, exhaust soot and surface noise.
# "cmu" matches the house style of the RMC14/CMU vehicles: the UPP tank's lighter, greyer olive, clean, with no
# dirt and almost no noise.
STYLES = {
    "realistic": {},
    "cmu": {
        "OUTLINE": (30, 31, 26),
        "B2": (132, 138, 108), "B1": (120, 125, 97), "B0": (112, 117, 89), "M0": (100, 105, 79),
        "D1": (83, 86, 66), "D2": (66, 69, 54), "D3": (48, 52, 41),
        "STEEL": (100, 102, 94), "STEEL_HI": (146, 148, 138), "STEEL_DARK": (60, 62, 56),
        "TRACK": (70, 70, 64), "TRACK_LINK": (44, 44, 40),
        "GLASS": (96, 150, 166), "GLASS_HI": (150, 206, 214),
        "LOG": (122, 98, 68), "DRUM": (100, 105, 79), "NET": (108, 108, 82),
        "DIRT": False, "NOISE": 1,
    },
}
DIRT = True
NOISE = 3
# Which of the three frames of the running tracks is drawn: the links move one pixel a frame.
TRACK_PHASE = 0
# The turret ring's centre is this far ahead of the hull's centre. The turret sheet is drawn with the ring at the
# centre of the frame, so the game can turn it on the spot, and moved forward by this much as the hull turns
# (the turret's directional pixel offsets).
RING_AHEAD = 6


def use_style(name):
    """Switches the palette and weathering; call before building the parts."""
    globals().update(STYLES[name])
WHITE = (206, 208, 196)
RED = (160, 44, 36)
RED_DARK = (110, 30, 26)


def clamp(c):
    return tuple(max(0, min(255, int(v))) for v in c)


def shade(c, d):
    return clamp((c[0] + d, c[1] + d, c[2] + d))


def mix(a, b, t):
    return clamp(tuple(a[i] + (b[i] - a[i]) * t for i in range(3)))


def noise(x, y, seed):
    """A repeatable value in 0..255 for a pixel."""
    h = (x * 73856093) ^ (y * 19349663) ^ (seed * 83492791)
    h = (h ^ (h >> 13)) * 1274126177
    return (h ^ (h >> 16)) & 255


LEVEL = (0, 0)
# How far up the screen one unit of height goes: the larger, the lower the viewing angle and the more of the sides
# shows.
HEIGHT_SCALE = 1.6
# The frame sits this far up from the centre of the canvas in every direction, to make room for parts lifted up the
# screen by their height; the same in every direction, so the vehicle doesn't jump as it turns.
FRAME_RAISE = 6


def at(z1, z0=None):
    """Sets the height of the parts made after it: tops at z1, sides down to z0."""
    global LEVEL
    LEVEL = (z1 if z0 is None else z0, z1)


def padded(geom):
    """Vehicle-space geometry moved into the frame: every number in it is a coordinate."""
    if isinstance(geom, (int, float)):
        return geom + PAD
    return type(geom)(padded(g) for g in geom)


class Part:
    """A shape in vehicle space, at the current height level.

    mode: solid (bevelled, with a side), flat, groove (welded seam / panel line), darken, lighten, dirt (dithered
    dust or soot).
    """

    def __init__(self, kind, geom, color=None, mode="solid", amount=0, edge=(12, -16), cast=None, radius=0,
                 chance=0.5, side=None, period=0, chamfer=0, tilt=None, tilt_amount=12, tag=None,
                 side_art=None, period_phase=None):
        self.kind, self.geom, self.color, self.mode = kind, geom, color, mode
        self.amount, self.edge, self.radius, self.chance = amount, edge, radius, chance
        self.cast = mode == "solid" if cast is None else cast
        self.z0, self.z1 = (round(z * HEIGHT_SCALE) for z in LEVEL)
        self.side = side if side is not None else (shade(color, -24) if color else None)
        self.period = period
        # A chamfer: a band this many pixels wide round the top, sloping away, lit by which way it faces on screen.
        self.chamfer = chamfer
        # A tilted plate: the vehicle-space direction (x, y) it faces, e.g. (0, -1) for a glacis facing forward.
        self.tilt, self.tilt_amount = tilt, tilt_amount
        self.tag = tag
        # {direction: (rows, colours)}: a picture painted on the side facing the viewer in that direction, top row
        # at the top of the side; "." leaves the pixel empty, any other character is looked up in colours.
        self.side_art = side_art or {}
        # {direction: shift} of the side's stripes (period), for the running tracks.
        self.period_phase = period_phase or {}

    def mask(self):
        m = Image.new("L", (S, S), 0)
        d = ImageDraw.Draw(m)
        k, g = self.kind, padded(self.geom)
        if k == "rect":
            d.rectangle(g, fill=255)
        elif k == "rrect":
            d.rounded_rectangle(g, radius=self.radius, fill=255)
        elif k == "ellipse":
            d.ellipse(g, fill=255)
        elif k == "ring":
            d.ellipse(g, outline=255, width=1)
        elif k == "poly":
            d.polygon(g, fill=255)
        elif k == "outline":
            d.polygon(g, outline=255)
        elif k == "line":
            d.line(g, fill=255, width=1)
        elif k == "points":
            for p in g:
                d.point(p, fill=255)
        return m


def solid(kind, geom, color, **kw):
    return Part(kind, geom, color, **kw)


def flat(kind, geom, color, **kw):
    return Part(kind, geom, color, mode="flat", **kw)


def groove(kind, geom, **kw):
    return Part(kind, geom, mode="groove", **kw)


def darken(kind, geom, amount=20, **kw):
    return Part(kind, geom, mode="darken", amount=amount, **kw)


def lighten(kind, geom, amount=14, **kw):
    return Part(kind, geom, mode="lighten", amount=amount, **kw)


def dirt(kind, geom, color=DUST, amount=0.45, chance=0.5, **kw):
    return Part(kind, geom, color, mode="dirt", amount=amount, chance=chance, **kw)


def era_row(x0, y0, x1, h, w, color=None, stagger=0, tilt=None):
    """A row of explosive reactive armour bricks with a bolt on each, B1 unless given a colour (looked up when
    called, so the style's palette applies)."""
    color = color or B1
    p = []
    x = x0 + stagger
    while x + w - 1 <= x1:
        p.append(solid("rect", (x, y0, x + w - 1, y0 + h - 1), color, edge=(14, -18), tilt=tilt, tilt_amount=14))
        p.append(darken("points", [(x + w // 2, y0 + h // 2)], 26))
        x += w + 1
    return p


def louvres(x0, y0, x1, y1, step=2):
    """A grille of slats: dark gaps with lit slat edges."""
    p = [solid("rect", (x0, y0, x1, y1), D2, edge=(-6, 8), cast=False)]
    p += [flat("line", ((x0 + 1, y), (x1 - 1, y)), M0) for y in range(y0 + 1, y1, step)]
    return p


def bolts_line(x0, x1, y, step=4, amount=22):
    return darken("points", [(x, y) for x in range(x0, x1 + 1, step)], amount)


# --- Hull (T-72) --------------------------------------------------------------------------------------------------
def hull_parts():
    p = []
    # Tracks: links every three pixels, steel pins and guide horns; their outer face shows the links too.
    at(3, 0)
    for x0, x1 in ((24, 35), (92, 103)):
        # The top run moves forward (up in vehicle space) as the tank drives.
        links = [y for y in range(5, 122) if (y - 5 + TRACK_PHASE) % 3 == 0]
        pins = [y for y in range(6, 122) if (y - 6 + TRACK_PHASE) % 3 == 0]
        p.append(solid("rect", (x0, 4, x1, 122), TRACK, edge=(10, -12), side=shade(TRACK, -8), period=3, tag="track",
                       period_phase={"E": -TRACK_PHASE, "W": TRACK_PHASE}))
        p += [flat("line", ((x0 + 1, y), (x1 - 1, y)), TRACK_LINK, tag="track") for y in links]
        p.append(flat("points", [(x, y) for x in (x0 + 2, x1 - 2) for y in pins], STEEL, tag="track"))
        mid = (x0 + x1) // 2
        p.append(flat("points", [(mid, y) for y in pins], STEEL_HI, tag="track"))
        p.append(dirt("rect", (x0, 4, x1, 122), chance=0.15, amount=0.3))
    # Folded dozer blade low under the glacis.
    at(2, 0)
    p.append(solid("rect", (38, 3, 89, 6), M0, edge=(10, -10)))
    p.append(bolts_line(41, 87, 4, 6, 18))
    # Hull roof and the sloped glacis; the glacis's lower edge is the front plate seen from the south.
    at(5, 2)
    p.append(solid("poly", [(39, 6), (88, 6), (91, 9), (91, 116), (88, 119), (39, 119), (36, 116), (36, 9)], B1,
                    chamfer=4))
    p.append(solid("poly", [(38, 5), (89, 5), (91, 8), (91, 27), (36, 27), (36, 8)], B1, side=M0, chamfer=2))
    at(6, 5)
    # The front row starts one brick in: none on the glacis's cut-off left corner.
    p += era_row(46, 8, 89, 6, 7)
    p += era_row(38, 15, 89, 6, 7, stagger=3)
    for x in (39, 85):
        p.append(solid("rect", (x, 22, x + 3, 25), STEEL_DARK, edge=(8, -6)))
        p.append(flat("points", [(x + 1, 23), (x + 2, 23)], GLASS_HI))
    at(5)
    p.append(groove("line", ((36, 27), (91, 27))))
    # Driver's hatch with its periscopes.
    at(6, 5)
    p.append(solid("ellipse", (58, 28, 69, 38), B0, chamfer=2))
    p.append(groove("ring", (60, 30, 67, 36)))
    p.append(flat("rect", (60, 28, 62, 28), GLASS))
    p.append(flat("rect", (65, 28, 67, 28), GLASS))
    p.append(darken("points", [(59, 33), (68, 33)], 24))
    # Turret ring (under the turret).
    at(5)
    p.append(solid("ellipse", (48, 42, 79, 73), BLACK, edge=(0, 0), cast=False))
    p.append(flat("ring", (48, 42, 79, 73), RIM))
    # Tow cables down the roof edges.
    for x in (37, 90):
        p.append(flat("line", ((x, 32), (x, 84)), D1))
        p.append(flat("points", [(x, y) for y in range(33, 84, 3)], STEEL))
    # Fenders over the tracks, their skirts hanging down the side: ERA boxes at the front, slat armour at the back,
    # stowage boxes, and the dust that collects on them.
    for x0, x1, ex, sx in ((24, 35, 24, 24), (92, 103, 101, 103)):
        at(4, 1)
        p.append(solid("rect", (x0, 12, x1, 115), B0, side=shade(B0, -20), period=8, chamfer=3))
        at(5, 4)
        for y in range(15, 79, 8):
            p.append(solid("rect", (ex, y, ex + 2, y + 6), B1, edge=(12, -14)))
        at(4)
        p.append(flat("line", ((sx, 82), (sx, 113)), D2))
        p.append(flat("points", [(sx, y) for y in range(83, 113, 3)], STEEL))
        p.append(groove("line", ((x0 + 1, 12), (x1 - 1, 12))))
        bx0, bx1 = (x0 + 4, x1 - 1) if x0 == 24 else (x0 + 1, x1 - 4)
        at(5, 4)
        p.append(solid("rect", (bx0, 84, bx1, 96), M0, chamfer=1))
        p.append(solid("rect", (bx0, 98, bx1, 110), M0, chamfer=1))
        p.append(flat("points", [((bx0 + bx1) // 2, 90), ((bx0 + bx1) // 2, 104)], STEEL_HI))
        at(4)
        p.append(dirt("rect", (x0, 12, x1, 115), chance=0.18, amount=0.35))
    # Spare track links stacked on the front of the left fender.
    at(5, 4)
    for y in (14, 18, 22):
        p.append(solid("rect", (26, y, 34, y + 2), TRACK, edge=(10, -10)))
        p.append(flat("points", [(27, y + 1), (33, y + 1)], STEEL))
        p.append(flat("points", [(30, y + 1)], STEEL_HI))
    # Two jerrycans on the right fender, with the X pressed into their sides.
    at(6, 4)
    for y in (40, 48):
        p.append(solid("rect", (94, y, 101, y + 6), M0, chamfer=1))
        p.append(darken("points", [(96, y + 1), (99, y + 1), (97, y + 2), (98, y + 2), (97, y + 4), (98, y + 4),
                                   (96, y + 5), (99, y + 5)], 16))
        p.append(flat("points", [(95, y)], STEEL_HI))
    # Unit sign on the front of the right fender: a triangle in a square, in white.
    at(4)
    p.append(flat("points", [(x, 15) for x in range(94, 101)] + [(x, 21) for x in range(94, 101)]
                  + [(94, y) for y in range(16, 21)] + [(100, y) for y in range(16, 21)]
                  + [(97, 17), (96, 18), (98, 18), (95, 19), (96, 19), (97, 19), (98, 19), (99, 19)], WHITE))
    # Engine deck: two side intakes, a transverse rear grille, bolted access panels.
    at(5)
    p.append(groove("line", ((36, 86), (91, 86))))
    p += louvres(40, 89, 55, 101)
    p += louvres(72, 89, 87, 101)
    at(6, 5)
    p.append(solid("rect", (58, 89, 69, 101), B0, chamfer=2))
    p.append(darken("points", [(59, 90), (68, 90), (59, 100), (68, 100)], 22))
    at(5)
    p += louvres(39, 104, 88, 110)
    # Exhaust on the left, with soot behind it.
    at(5, 4)
    p.append(solid("rect", (27, 98, 33, 103), STEEL_DARK, edge=(6, -6)))
    at(4)
    p.append(dirt("rect", (25, 96, 36, 116), color=(22, 22, 18), amount=0.6, chance=0.55))
    # Unditching log and the two fuel drums across the rear; their ends face the viewer when it faces north.
    at(6, 4)
    p.append(solid("rect", (37, 112, 90, 116), LOG, edge=(14, -18), chamfer=2))
    p += [flat("line", ((x, 112), (x, 116)), STEEL_DARK) for x in (45, 82)]
    p.append(flat("points", [(x, 114) for x in range(40, 88, 7)], shade(LOG, -20)))
    at(6, 2)
    for x0, x1 in ((38, 61), (66, 89)):
        p.append(solid("rrect", (x0, 117, x1, 122), DRUM, radius=2, period=6, chamfer=2))
        p += [flat("line", ((x, 118), (x, 121)), shade(DRUM, -14)) for x in (x0 + 5, x1 - 5)]
        p.append(flat("points", [(x0 + 2, 119)], STEEL))
    at(5)
    p.append(flat("points", [(36, 118), (91, 118)], (120, 44, 36)))
    p.append(dirt("rect", (36, 100, 91, 122), chance=0.12, amount=0.3))
    return p


# --- Turret (BMPT combat module) ------------------------------------------------------------------------------------
# What makes it a BMPT from above: a long armoured housing on the roof for the twin 2A42s, running from the middle
# of the turret to well past its front, the two barrels side by side close together; an Ataka container tight
# against each side of the turret, nearly as long as it and level with the housing at the front; and a small,
# low, wedge-fronted turret between them, standing above the hull.
def turret_parts():
    p = []
    # Stowage box across the back.
    at(7, 4)
    p.append(solid("rect", (49, 81, 79, 88), M0, chamfer=2))
    at(9, 7)
    p.append(solid("rrect", (50, 81, 78, 85), NET, radius=2, chamfer=2))
    p.append(flat("points", [(x, y) for x in range(51, 78) for y in range(82, 85) if (x + 2 * y) % 4 == 0], D1))
    p += [flat("line", ((x, 81), (x, 85)), shade(NET, -18)) for x in (55, 73)]
    p.append(groove("line", ((64, 82), (64, 87))))
    p.append(flat("points", [(52, 84), (76, 84)], STEEL))
    # Low turret, its front cheeks closing to a wedge on the housing.
    at(8, 4)
    body = [(55, 37), (73, 37), (86, 50), (86, 76), (81, 82), (47, 82), (42, 76), (42, 50)]
    p.append(solid("poly", body, B1, chamfer=4))
    p.append(groove("outline", [(56, 41), (72, 41), (82, 51), (82, 74), (79, 78), (49, 78), (46, 74), (46, 51)]))
    # ERA on the sloped cheeks, stepping back from the housing.
    at(9, 8)
    for i, y in enumerate((40, 44, 48)):
        p.append(solid("rect", (53 - 3 * i - 4, y, 53 - 3 * i, y + 3), B0, edge=(14, -16)))
        p.append(solid("rect", (75 + 3 * i, y, 75 + 3 * i + 4, y + 3), B0, edge=(14, -16)))
    # Smoke grenade dischargers on the cheeks, three a side.
    at(8)
    p.append(flat("points", [(44, 54), (44, 57), (44, 60), (84, 54), (84, 57), (84, 60)], BLACK))
    p.append(darken("points", [(45, 54), (45, 57), (45, 60), (83, 54), (83, 57), (83, 60)], 18))
    # Ataka containers tight against each side, on trunnions: long boxes with ribs, a lid on the front.
    for x0, x1, tx0, tx1 in ((32, 41, 41, 43), (87, 96, 85, 87)):
        at(8, 6)
        p.append(solid("rect", (tx0, 54, tx1, 62), STEEL_DARK, edge=(8, -8)))
        at(10, 6)
        p.append(solid("rrect", (x0, 27, x1, 74), B0, radius=2, period=12, chamfer=3,
                       tag="near-west" if x0 < 64 else "near-east"))
        p.append(flat("rect", (x0 + 1, 28, x1 - 1, 31), M0))
        p.append(solid("ellipse", (x0 + 2, 27, x1 - 2, 31), D1, edge=(10, -10)))
        p.append(groove("line", ((x0 + 1, 33), (x1 - 1, 33))))
        p.append(groove("line", ((x0 + 1, 68), (x1 - 1, 68))))
        p += [groove("line", ((x0 + 2, y), (x1 - 2, y))) for y in (44, 56)]
        p.append(lighten("line", ((x0 + 2, 35), (x0 + 2, 66)), 8))
        p.append(bolts_line(x0 + 2, x1 - 2, 71, 3, 20))
        p += star((x0 + x1) // 2 + 1, 62)
        p.append(dirt("rect", (x0, 27, x1, 74), chance=0.1, amount=0.3))
    # The long armoured housing over the cannons, from the middle of the roof to well past the front.
    at(11, 7)
    p.append(solid("poly", [(58, 26), (70, 26), (72, 29), (72, 66), (56, 66), (56, 29)], B0, chamfer=3, tilt=None))
    p.append(solid("rect", (57, 26, 71, 30), M0, chamfer=1))
    p.append(groove("line", ((57, 34), (71, 34))))
    p.append(groove("line", ((57, 52), (71, 52))))
    p.append(groove("line", ((64, 31), (64, 34))))
    # Louvred top over the breeches, and bolts along the housing.
    p.append(solid("rect", (59, 36, 69, 49), D2, edge=(-6, 8), cast=False))
    p += [flat("line", ((60, y), (68, y)), M0) for y in range(37, 49, 2)]
    p.append(darken("points", [(57, y) for y in range(32, 65, 5)] + [(71, y) for y in range(32, 65, 5)], 20))
    p.append(lighten("line", ((57, 54), (57, 64)), 10))
    # Twin 2A42 barrels, side by side and close together, with perforated muzzle brakes.
    for x in (60, 66):
        at(10, 8)
        p.append(solid("rect", (x - 1, 19, x + 2, 27), STEEL, edge=(14, -14), chamfer=1))
        at(10, 9)
        p.append(solid("rect", (x, -2, x + 1, 20), STEEL, edge=(16, -12)))
        at(10, 8)
        p.append(solid("rect", (x - 1, -5, x + 2, -1), STEEL_DARK, edge=(12, -4), chamfer=1))
        p.append(flat("points", [(x, -5), (x + 1, -5)], BLACK))
        p.append(darken("points", [(x - 1, -3), (x + 2, -3)], 14))
    # Coaxial machine gun in a small box on the right of the housing.
    at(10, 7)
    p.append(solid("rect", (72, 31, 75, 39), B0, chamfer=1))
    at(10, 9)
    p.append(solid("rect", (73, 24, 74, 31), STEEL_DARK, edge=(10, -8)))
    # Gunner's sight in a big armoured box, front left of the roof.
    at(11, 8)
    p.append(solid("rect", (46, 50, 54, 60), B0, chamfer=2))
    p.append(flat("rect", (47, 50, 53, 52), GLASS))
    p.append(flat("points", [(48, 50), (49, 50)], GLASS_HI))
    p.append(groove("line", ((47, 56), (53, 56))))
    # Commander's panoramic sight, back right, under its armoured hood.
    at(10, 8)
    p.append(solid("ellipse", (73, 64, 83, 74), B0, chamfer=2))
    at(12, 9)
    p.append(solid("rect", (75, 60, 81, 67), M0, chamfer=1))
    p.append(flat("rect", (76, 60, 80, 61), GLASS))
    p.append(flat("points", [(77, 60)], GLASS_HI))
    # Hatch with hinge, back left.
    at(9, 8)
    p.append(solid("ellipse", (45, 64, 55, 74), B1, chamfer=2))
    p.append(groove("ring", (46, 65, 54, 73)))
    p.append(solid("rect", (48, 63, 52, 64), D1, edge=(6, -6)))
    p.append(darken("points", [(47, 69), (53, 69)], 18))
    at(8)
    p.append(bolts_line(59, 69, 76, 5, 18))
    p.append(dirt("poly", body, chance=0.08, amount=0.3))
    return p


# The antenna stands up from this mount, so it is drawn straight up the screen whichever way the vehicle faces.
# Whip antennas: (x, y) mount in vehicle space, height of the mount, length of the whip.
ANTENNAS = [((80, 79), 8, 16), ((48, 79), 8, 12)]
# The tactical number, painted on the side of the Ataka container facing the viewer.
TACTICAL_NUMBER = "201"
DIGITS = {
    "0": ("111", "101", "101", "101", "111"), "1": ("010", "110", "010", "010", "111"),
    "2": ("111", "001", "111", "100", "111"), "3": ("111", "001", "011", "001", "111"),
    "4": ("101", "101", "111", "001", "001"), "5": ("111", "100", "111", "001", "111"),
    "6": ("111", "100", "111", "101", "111"), "7": ("111", "001", "010", "010", "010"),
    "8": ("111", "101", "111", "101", "111"), "9": ("111", "101", "111", "001", "111"),
}
# A five-pixel star.
STAR = ("..#..", "#####", ".###.", ".#.#.", "#...#")

ROT = {"S": Image.Transpose.ROTATE_180, "N": None,
       "E": Image.Transpose.ROTATE_270, "W": Image.Transpose.ROTATE_90}


def to_world(x, y, direction):
    if direction == "N":
        return x, y
    if direction == "S":
        return S - 1 - x, S - 1 - y
    if direction == "E":
        return S - 1 - y, x
    return y, S - 1 - x


def rotate_vector(vx, vy, direction):
    """A vehicle-space direction as it points on screen."""
    if direction == "N":
        return vx, vy
    if direction == "S":
        return -vx, -vy
    if direction == "E":
        return -vy, vx
    return vy, -vx


def facing_light(wx, wy):
    """How lit a slope facing (wx, wy) on screen is, -1..1: the light comes from the top left, more from the top."""
    return -0.6 * wx - 1.0 * wy


# How much a chamfer facing up, left, down or right is lightened at its outer edge.
CHAMFER_LIGHT = {(0, -1): 22, (-1, 0): 12, (0, 1): -26, (1, 0): -16}


def chamfer_light(tp, x, y, width):
    """The shading of a top pixel within `width` of the top's edge: by the edge it is nearest, stronger outward."""
    best = None
    for (dx, dy), amount in CHAMFER_LIGHT.items():
        for d in range(1, width + 1):
            nx, ny = x + dx * d, y + dy * d
            if not (0 <= nx < C and 0 <= ny < C) or not tp[nx, ny]:
                # Vertical edges win ties: the light is mostly from the top.
                key = (d, 0 if dx == 0 else 1)
                if best is None or key < best[0]:
                    best = (key, amount)
                break
    if best is None:
        return 0
    d = best[0][0]
    return round(best[1] * (width - d + 1) / width)


def placed(part, direction):
    """The part's footprint, rotated to the direction, on the big canvas."""
    m = part.mask()
    t = ROT[direction]
    if t is not None:
        m = m.transpose(t)
    big = Image.new("L", (C, C), 0)
    big.paste(m, (M, M))
    return big


def shifted(mask, dy):
    out = Image.new("L", (C, C), 0)
    out.paste(mask, (0, -dy))
    return out


def paint_number(px, parts, direction):
    """Paints the tactical number upright on the side of the Ataka container that faces the viewer, when the
    vehicle faces east or west and that side shows."""
    tag = {"E": "near-east", "W": "near-west"}.get(direction)
    if tag is None:
        return
    part = next((q for q in parts if q.tag == tag), None)
    if part is None:
        return
    fp = placed(part, direction).load()
    cols = [x for x in range(C) if any(fp[x, y] for y in range(C))]
    # The bottom edge of the footprint, where the side meets the ground, under the middle of the container.
    cx = (cols[0] + cols[-1]) // 2
    bottom = max(y for y in range(C) if fp[cx, y])
    top_row = bottom - part.z1 + 1
    width = len(TACTICAL_NUMBER) * 4 - 1
    x0 = cx - width // 2
    for i, ch in enumerate(TACTICAL_NUMBER):
        for r, row in enumerate(DIGITS[ch]):
            for c, bit in enumerate(row):
                if bit == "1":
                    px[x0 + i * 4 + c, top_row + r] = WHITE + (255,)


def star(cx, cy):
    """A red star with a darker edge, centred on (cx, cy) in vehicle space."""
    pts = [(cx - 2 + c, cy - 2 + r) for r, row in enumerate(STAR) for c, ch in enumerate(row) if ch == "#"]
    edge = [(cx - 2 + c, cy - 2 + r) for r, row in enumerate(STAR) for c, ch in enumerate(row)
            if ch == "#" and (r == len(STAR) - 1 or STAR[r + 1][c] != "#")]
    return [flat("points", pts, RED), flat("points", edge, RED_DARK)]


def render(parts, direction, seed, drop_shadow=False, antenna=False):
    img = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    px = img.load()
    # Depth buffer. The viewer looks from the south and above, so a point on screen row y at height z stands on
    # the ground at row y + z, and of two points on the same pixel the one standing further south is in front.
    depth = [[-10 ** 9] * C for _ in range(C)]
    # The tag of the part that drew each pixel, so the tracks can be cut out for their own layer.
    owner = [[None] * C for _ in range(C)]
    for n, part in enumerate(parts):
        foot = placed(part, direction)
        top = shifted(foot, part.z1)
        tp = top.load()
        cover = [(x, y) for y in range(C) for x in range(C) if tp[x, y]]
        if part.mode == "dirt" and not DIRT:
            continue
        if part.mode in ("groove", "darken", "lighten", "dirt"):
            # Markings only go on the surface they sit on, not on whatever stands in front of it.
            for x, y in cover:
                c = px[x, y]
                if c[3] == 0 or depth[y][x] > y + part.z1:
                    continue
                if part.mode == "groove":
                    px[x, y] = shade(c[:3], -16) + (255,)
                    nx, ny = x + 1, y + 1
                    if nx < C and ny < C and not tp[nx, ny] and px[nx, ny][3] and depth[ny][nx] <= ny + part.z1:
                        px[nx, ny] = shade(px[nx, ny][:3], 7) + (255,)
                elif part.mode == "dirt":
                    if noise(x, y, seed * 31 + n) < part.chance * 256:
                        px[x, y] = mix(c[:3], part.color, part.amount) + (255,)
                else:
                    d = -part.amount if part.mode == "darken" else part.amount
                    px[x, y] = shade(c[:3], d) + (255,)
            continue
        # The side facing the viewer: the footprint swept from z0 to z1, less the top.
        if part.mode == "solid" and part.z1 > part.z0:
            # For each pixel of the side, the highest level that shows there.
            level = {}
            for z in range(part.z0, part.z1):
                lp = shifted(foot, z).load()
                for y in range(C):
                    for x in range(C):
                        if lp[x, y]:
                            level[(x, y)] = z
            bottom = shifted(foot, part.z0).load()
            height = max(1, part.z1 - part.z0 - 1)
            art = part.side_art.get(direction)
            if art:
                xs = [x for (x, y) in level]
                art_x0 = min(xs)
            for (x, y), z in level.items():
                if not tp[x, y] and y + z >= depth[y][x]:
                    if art:
                        rows, colours = art
                        row = rows[min(part.z1 - 1 - z, len(rows) - 1)]
                        ch = row[min(x - art_x0, len(row) - 1)]
                        if ch == ".":
                            continue
                        px[x, y] = colours[ch] + (255,)
                        depth[y][x] = y + z
                        owner[y][x] = part.tag
                        continue
                    c = shade(part.side, -round(12 * (1 - (z - part.z0) / height)))
                    if part.period and (x + part.period_phase.get(direction, 0)) % part.period == 0:
                        c = shade(c, -12)
                    if bottom[x, y] and (y + 1 >= C or not bottom[x, y + 1]):
                        c = shade(c, -12)
                    px[x, y] = c + (255,)
                    depth[y][x] = y + z
                    owner[y][x] = part.tag
        if part.cast:
            shaded = set()
            for d, amount in ((1, -12), (2, -6)):
                for x, y in cover:
                    for dx, dy in ((d, d), (d, 0), (0, d)):
                        nx, ny = x + dx, y + dy
                        if (nx < C and ny < C and not tp[nx, ny] and (nx, ny) not in shaded and px[nx, ny][3] == 255
                                and depth[ny][nx] <= y + part.z1):
                            px[nx, ny] = shade(px[nx, ny][:3], amount) + (255,)
                            shaded.add((nx, ny))
        hi, lo = part.edge
        base = part.color
        if part.mode == "solid" and part.tilt:
            base = shade(base, facing_light(*rotate_vector(*part.tilt, direction)) * part.tilt_amount)
        for x, y in cover:
            if y + part.z1 < depth[y][x]:
                continue
            depth[y][x] = y + part.z1
            c = base
            if part.mode == "solid":
                if part.chamfer:
                    c = shade(c, chamfer_light(tp, x, y, part.chamfer))
                t_ = not tp[x, y - 1]
                l_ = not tp[x - 1, y]
                b_ = y == C - 1 or not tp[x, y + 1]
                r_ = x == C - 1 or not tp[x + 1, y]
                if b_ or r_:
                    c = shade(c, lo)
                elif t_ or l_:
                    c = shade(c, hi)
            px[x, y] = tuple(c) + (255,)
            owner[y][x] = part.tag
    # Surface noise: paint and steel are never one flat colour.
    for y in range(C):
        for x in range(C):
            c = px[x, y]
            if c[3] == 255:
                px[x, y] = shade(c[:3], noise(x, y, seed) % (2 * NOISE + 1) - NOISE) + (255,)
    # Dark outline round the silhouette.
    solid_px = {(x, y) for y in range(C) for x in range(C) if px[x, y][3] == 255}
    for x, y in [(x, y) for y in range(C) for x in range(C) if (x, y) not in solid_px]:
        if any((x + dx, y + dy) in solid_px for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
            px[x, y] = OUTLINE + (255,)
    if antenna:
        for (mx, my), mz, length in ANTENNAS:
            ax, ay = to_world(mx + PAD, my + PAD, direction)
            ax, ay = ax + M, ay + M - round(mz * HEIGHT_SCALE)
            px[ax, ay] = D3 + (255,)
            px[ax + 1, ay] = D2 + (255,)
            for i in range(1, length):
                px[ax, ay - i] = (STEEL_DARK if i < length - 3 else STEEL) + (255,)
        paint_number(px, parts, direction)
    if drop_shadow:
        solid_px = {(x, y) for y in range(C) for x in range(C) if px[x, y][3] == 255}
        for x, y in list(solid_px):
            for d in (1, 2):
                nx, ny = x + d, y + d
                if nx < C and ny < C and px[nx, ny][3] == 0:
                    px[nx, ny] = SHADOW
    track = Image.new("L", (C, C), 0)
    tk = track.load()
    for y in range(C):
        for x in range(C):
            if owner[y][x] == "track" and px[x, y][3] == 255:
                tk[x, y] = 255
    img.track_mask = track
    return img


def crop_box(layers, direction):
    """The frame: the centre of the big canvas, the same in every direction so the vehicle doesn't jump as it
    turns. Warns if anything falls outside it."""
    box = (M, M - FRAME_RAISE, M + S, M - FRAME_RAISE + S)
    for l in layers:
        b = l.getbbox()
        if b and (b[0] < box[0] or b[1] < box[1] or b[2] > box[2] or b[3] > box[3]):
            print(f"warning: {direction} reaches {b}, outside the frame {box}; it will be clipped")
    return box


def sheet(frames):
    """RSI sheet from {direction: [frames]}: a row per direction (S, N, E, W), a column per frame."""
    n = len(frames["S"])
    out = Image.new("RGBA", (S * n, S * 4), (0, 0, 0, 0))
    for r, d in enumerate("SNEW"):
        for i, fr in enumerate(frames[d]):
            out.paste(fr, (i * S, r * S))
    return out


def moved(img, dx, dy):
    out = Image.new("RGBA", img.size, (0, 0, 0, 0))
    out.paste(img, (dx, dy))
    return out


def render_all():
    """Every frame the game needs, by direction: the hull, the turret (ring at the centre), the three frames of
    the running tracks, and the tracks wrecked."""
    global TRACK_PHASE
    out = {}
    for d in "SNEW":
        hulls = []
        for phase in range(3):
            TRACK_PHASE = phase
            hulls.append(render(hull_parts(), d, 1))
        TRACK_PHASE = 0
        turret = render(turret_parts(), d, 2, drop_shadow=True, antenna=True)
        # Back by the ring's distance ahead of the centre, so the ring sits at the centre of the frame.
        turret = moved(turret, *rotate_vector(0, RING_AHEAD, d))
        box = crop_box([hulls[0], turret], d)
        wheels = []
        for h in hulls:
            w = Image.new("RGBA", (C, C), (0, 0, 0, 0))
            w.paste(h, (0, 0), h.track_mask)
            wheels.append(w.crop(box))
        # Wrecked: the tracks darkened, with broken links.
        wreck = wheels[0].copy()
        wp = wreck.load()
        for y in range(S):
            for x in range(S):
                c = wp[x, y]
                if c[3]:
                    dark = 0.45 if noise(x, y, 7) % 5 else 0.25
                    wp[x, y] = tuple(round(v * dark) for v in c[:3]) + (255,)
        out[d] = {"base": [hulls[0].crop(box)], "turret": [turret.crop(box)], "wheels_0": wheels,
                  "wheels_1": [wreck]}
    return out


def frame(sh, i):
    return sh.crop(((i % 2) * S, (i // 2) * S, (i % 2 + 1) * S, (i // 2 + 1) * S))


# States the UPP tank's art has that the game may set on this vehicle's layers (hardpoints, damage): this art
# draws them all into the hull and turret, so they are left empty here. "blank" is the empty overlay of the
# weapons whose barrels are drawn on the turret.
BLANK_STATES = [
    ("ARMOR", 1), ("reactive_armor_0", 4), ("reactive_armor_1", 4), ("damaged_hardpt_armor", 4), ("PRIMARY", 1),
    ("SECONDARY", 1), ("damaged_hardpt_secondary", 4), ("SUPPORT", 1), ("warray_0", 4), ("warray_1", 4),
    ("odrive_enhancer_0", 4), ("odrive_enhancer_1", 4), ("slauncher_0", 4), ("slauncher_1", 4), ("slauncher_2", 4),
    ("artillerymod_0", 4), ("artillerymod_1", 4), ("damaged_hardpt_support", 4), ("SUPPORT TURRET", 1),
    ("turret_slauncher_0", 4), ("turret_slauncher_1", 4), ("turret_slauncher_2", 4), ("MISC", 1),
    ("vehicle_clamp", 4), ("empty fuel", 4), ("damaged_frame", 4), ("damaged_turret", 4), ("blank", 4),
]
WHEEL_DELAY = 0.1


def main(rsi_dir, preview=None, style="realistic"):
    use_style(style)
    rsi = Path(rsi_dir)
    rsi.mkdir(parents=True, exist_ok=True)
    frames = render_all()
    by_state = {k: {d: frames[d][k] for d in "SNEW"} for k in ("base", "turret", "wheels_0", "wheels_1")}
    # The 2x2 layout of the single-frame states, as before.
    def square(st):
        out = Image.new("RGBA", (S * 2, S * 2), (0, 0, 0, 0))
        for i, d in enumerate("SNEW"):
            out.paste(st[d][0], ((i % 2) * S, (i // 2) * S))
        return out
    base, turret = square(by_state["base"]), square(by_state["turret"])
    base.save(rsi / "bmpt_base.png")
    turret.save(rsi / "bmpt_turret.png")
    sheet(by_state["wheels_0"]).save(rsi / "wheels_0.png")
    square(by_state["wheels_1"]).save(rsi / "wheels_1.png")
    states = [{"name": "bmpt_base", "directions": 4}, {"name": "bmpt_turret", "directions": 4},
              {"name": "wheels_0", "directions": 4, "delays": [[WHEEL_DELAY] * 3 for _ in range(4)]},
              {"name": "wheels_1", "directions": 4}]
    for name, dirs in BLANK_STATES:
        Image.new("RGBA", (S * 2, S * 2) if dirs == 4 else (S, S), (0, 0, 0, 0)).save(rsi / f"{name}.png")
        states.append({"name": name, "directions": dirs} if dirs == 4 else {"name": name})
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for CMU14 at the scale, layering and view of the RMC14 UPP tank (spptank.rsi)",
        "size": {"x": S, "y": S},
        "states": states,
    }
    (rsi / "meta.json").write_text(json.dumps(meta, indent=4) + "\n", encoding="utf-8")
    if not preview:
        return
    # Preview: hull, turret and the two together in the four directions, on grey, at twice the size. Together,
    # the turret is moved forward again by the ring's distance, as the game does.
    full = Image.new("RGBA", (S * 2, S * 2), (0, 0, 0, 0))
    for i, d in enumerate("SNEW"):
        fwd = rotate_vector(0, -RING_AHEAD, d)
        cell = Image.alpha_composite(by_state["base"][d][0], moved(by_state["turret"][d][0], *fwd))
        full.paste(cell, ((i % 2) * S, (i // 2) * S))
    pv = Image.new("RGBA", (S * 4, S * 3), (60, 60, 60, 255))
    for r, sh in enumerate((base, turret, full)):
        for i in range(4):
            bg = Image.new("RGBA", (S, S), (60, 60, 60, 255))
            pv.paste(Image.alpha_composite(bg, frame(sh, i)), (i * S, r * S))
    pv.resize((pv.width * 2, pv.height * 2), Image.NEAREST).save(preview)


if __name__ == "__main__":
    args = sys.argv[1:]
    style = "realistic"
    if "--style" in args:
        i = args.index("--style")
        style = args[i + 1]
        del args[i:i + 2]
    main(*args[:2], style=style)
