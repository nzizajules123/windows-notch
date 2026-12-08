"""The sky: the real weather where you are, and the Christmas / New Year season.

- Weather: from Open-Meteo (free, no key) every 15 minutes, for the city you set ("set my weather city to Kigali")
  or a rough city-level guess from your internet connection.
- SkyScene: drawn with Cairo, small inside the island's pill, big on the privacy and break screens — a realistic sun
  crossing the sky through the day, the moon in its real phase and stars at night, clouds, rain, snow at different
  depths, wind, fog, thunder with lightning; in the holiday season snow and (big) a string of twinkling Christmas
  lights, a decorated tree with presents and a snowbank.
- Fireworks: a click-through window under the island for New Year.
"""
import datetime as dt
import json
import math
import random
import threading
import time
import urllib.parse
import urllib.request

import cairo
from gi.repository import Gdk, GLib, Gtk

from .config import log

CLEAR, PARTLY, CLOUDY, FOG, RAIN, SNOW, THUNDER = "clear", "partly", "cloudy", "fog", "rain", "snow", "thunder"


def _get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "NotchLinux-Weather"})
    with urllib.request.urlopen(req, timeout=12) as r:
        return json.loads(r.read().decode("utf-8"))


def from_code(c):
    if c == 0: return CLEAR
    if c in (1, 2): return PARTLY
    if c == 3: return CLOUDY
    if c in (45, 48): return FOG
    if 51 <= c <= 67 or 80 <= c <= 82: return RAIN
    if 71 <= c <= 77 or c in (85, 86): return SNOW
    if c >= 95: return THUNDER
    return CLOUDY


class Weather:
    def __init__(self):
        self.sky, self.windy, self.temp, self.wind = CLEAR, False, float("nan"), 0.0
        self.sunrise = self.sunset = self.next_sunrise = None
        self.place, self.updated = "", 0.0
        self._where, self._where_for, self._busy = None, None, False

    @property
    def has_data(self):
        return self.updated > 0

    def now(self):
        """(sky, windy, f, night): how far the sun — or at night the moon — is across its path, 0..1. None before data."""
        if not self.has_data:
            return None
        t = dt.datetime.now()
        if self.sunrise <= t <= self.sunset:
            return self.sky, self.windy, (t - self.sunrise) / (self.sunset - self.sunrise), False
        a = self.sunset if t > self.sunset else self.sunset - dt.timedelta(days=1)
        b = self.next_sunrise if t > self.sunset else self.sunrise
        return self.sky, self.windy, max(0.0, min(1.0, (t - a) / (b - a))), True

    def describe(self):
        d = {CLEAR: "clear and sunny", PARTLY: "partly cloudy", CLOUDY: "cloudy", FOG: "foggy", RAIN: "raining", SNOW: "snowing",
             THUNDER: "stormy (thunder)"}[self.sky]
        return d + (" and windy" if self.windy else "")

    def refresh(self, city=None, done=None):
        """Fetches the forecast on a thread; done() is called on the GTK main loop afterwards."""
        if self._busy:
            return
        self._busy = True

        def work():
            try:
                if self._where is None or self._where_for != (city or ""):
                    self._where, self._where_for = self._locate(city), city or ""
                if not self._where:
                    return
                lat, lon, name = self._where
                j = _get(f"https://api.open-meteo.com/v1/forecast?latitude={lat:.3f}&longitude={lon:.3f}"
                         "&current=temperature_2m,weather_code,wind_speed_10m,is_day&daily=sunrise,sunset&forecast_days=2&timezone=auto")
                cur = j["current"]
                self.temp, self.wind = cur["temperature_2m"], cur["wind_speed_10m"]
                self.sky, self.windy = from_code(cur["weather_code"]), cur["wind_speed_10m"] >= 25
                rises, sets = j["daily"]["sunrise"], j["daily"]["sunset"]
                self.sunrise, self.sunset = dt.datetime.fromisoformat(rises[0]), dt.datetime.fromisoformat(sets[0])
                self.next_sunrise = dt.datetime.fromisoformat(rises[1]) if len(rises) > 1 else self.sunrise + dt.timedelta(days=1)
                self.place, self.updated = name, time.time()
                log(f"weather: {self.describe()}, {self.temp:.0f}°C{' in ' + name if name else ''}")
            except Exception as e:  # noqa: BLE001
                log(f"weather: {e}")
            finally:
                self._busy = False
                if done:
                    GLib.idle_add(lambda: (done(), False)[1])
        threading.Thread(target=work, daemon=True).start()

    @staticmethod
    def _locate(city):
        if city:
            try:
                r = _get("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + urllib.parse.quote(city)).get("results") or []
                if r:
                    return r[0]["latitude"], r[0]["longitude"], r[0].get("name", city)
            except Exception as e:  # noqa: BLE001
                log(f"weather: city {e}")
        try:
            r = _get("https://ipapi.co/json/")
            return r["latitude"], r["longitude"], r.get("city", "")
        except Exception as e:  # noqa: BLE001
            log(f"weather: location {e}")
            return None


# ---------------------------------------------------------------- the holiday calendar
def season(d=None):
    d = d or dt.date.today()
    if d.month == 12 and d.day <= 26:
        return "christmas"
    if (d.month == 12 and d.day >= 27) or (d.month == 1 and d.day == 1):
        return "newyear"
    return ""


def greeting(d=None):
    d = d or dt.date.today()
    if d.month == 12 and d.day <= 23: return f"🎄 {25 - d.day} days to Christmas!"
    if d.month == 12 and d.day == 24: return "🎄 It's Christmas Eve! 🎁"
    if d.month == 12 and d.day == 25: return "🎅 Merry Christmas! 🎄"
    if d.month == 12 and d.day == 26: return "🎁 Hope you had a lovely Christmas!"
    if d.month == 12 and d.day <= 30: return f"🎆 {32 - d.day} days to {d.year + 1}!"
    if d.month == 12 and d.day == 31: return f"🎆 Last day of {d.year}! See you in {d.year + 1} ✨"
    if d.month == 1 and d.day == 1: return f"🎉 Happy New Year {d.year}! 🎆"
    return None


# ---------------------------------------------------------------- drawing
BULBS = [(1, .23, .23), (1, .78, .23), (.24, .84, .43), (.25, .66, 1), (1, .36, .78)]
GOLDS = [(1, .84, .42), (1, .96, .84), (1, .72, .25), (1, .91, .66), (1, .78, .23)]


def _mix(a, b, k):
    return tuple(x + (y - x) * k for x, y in zip(a, b))


def _soft(cr, x, y, r, rgb, alpha):
    if r <= 0 or alpha <= 0.01:
        return
    g = cairo.RadialGradient(x, y, 0, x, y, r)
    g.add_color_stop_rgba(0, *rgb, alpha)
    g.add_color_stop_rgba(0.35, *rgb, alpha * 0.43)
    g.add_color_stop_rgba(1, *rgb, 0)
    cr.set_source(g)
    cr.arc(x, y, r, 0, 2 * math.pi)
    cr.fill()


def _oval(cr, x, y, rx, ry, source):
    """A soft unit-circle gradient stretched into place. (Fill before restore(): restore() also brings back the old
    source, so filling after it would paint the shape in whatever colour came before — black.)"""
    if rx <= 0 or ry <= 0:
        return
    cr.save()
    cr.translate(x, y)
    cr.scale(rx, ry)
    cr.set_source(source)
    cr.arc(0, 0, 1, 0, 2 * math.pi)
    cr.fill()
    cr.restore()


def _unit_glow(rgb, a0, a1):
    g = cairo.RadialGradient(0, 0, 0, 0, 0, 1)
    g.add_color_stop_rgba(0, *rgb, a0)
    g.add_color_stop_rgba(0.55, *rgb, a1)
    g.add_color_stop_rgba(1, *rgb, 0)
    return g


CLOUD_LIGHT = _unit_glow((.91, .93, .96), .23, .10)
CLOUD_DARK = _unit_glow((.54, .58, .66), .28, .13)
CLOUD_LIGHT_S = _unit_glow((.91, .93, .96), .14, .05)   # lighter in the small pill
CLOUD_DARK_S = _unit_glow((.54, .58, .66), .2, .08)


class SkyScene:
    def __init__(self, big):
        self.big = big
        self.rng = random.Random()
        self.w = self.h = 0
        self.t = 0.0
        self.flakes, self.drops, self.splashes, self.streaks, self.stars = [], [], [], [], []
        self.clouds = [[0, 0, 0, 0] for _ in range(5)]
        self.bulbs, self.tree_lights = [], []
        self.flash_until, self.next_flash, self.bolt = 0, time.time() + 4, None
        self.decor = None

    def _u(self):
        return self.h / 1080 if self.big else self.h / 32

    def _r(self, a, b):
        return a + self.rng.random() * (b - a)

    def _layout(self, w, h):
        self.w, self.h = w, h
        u = self._u()
        self.stars = [(self._r(0, w), self._r(0, h * (0.62 if self.big else 0.9)), self._r(0.6, 1.9) * (u if self.big else 0.5), self._r(0, 6.28))
                      for _ in range(150 if self.big else 7)]
        for c in self.clouds:
            c[:] = [self._r(-0.1, 1.1) * w, h * (self._r(0.06, 0.36) if self.big else self._r(0.28, 0.5)),
                    h * self._r(0.04, 0.07) if self.big else h * 0.24, self._r(8, 18) * u]
        self.flakes, self.drops, self.streaks = [], [], []
        if self.big:
            self._layout_christmas()

    def _layout_christmas(self):
        w, h, u = self.w, self.h, self._u()
        self.ground = h * 0.962
        self.tree_h = min(h * 0.42, w * 0.5)
        self.tree_w = self.tree_h * 0.64
        self.tree_x = max(self.tree_w * 0.62, w * 0.11)
        self.star_y = self.ground - self.tree_h * 0.97
        self.bulbs = []
        spans, sag, idx = 5, h * 0.042, 0
        self.wire = []
        for s in range(spans):
            x0, x1 = w * s / spans, w * (s + 1) / spans
            self.wire.append([(x0 + (x1 - x0) * q / 24, 3 * u + sag * 4 * (q / 24) * (1 - q / 24)) for q in range(25)])
            n = max(4, int((x1 - x0) / (54 * u)))
            for b in range(1, n):
                q = b / n
                self.bulbs.append((x0 + (x1 - x0) * q, 3 * u + sag * 4 * q * (1 - q), idx % 5, self._r(0, 6.28)))
                idx += 1
        self.tree_lights = []
        for y0, hw, sg in self._garlands():
            for i in range(9):
                q = i / 8
                self.tree_lights.append((self.tree_x - hw + 2 * hw * q, y0 + sg * 4 * q * (1 - q), self.rng.randrange(5), self._r(0, 6.28)))
        self.decor = cairo.ImageSurface(cairo.FORMAT_ARGB32, max(1, int(w)), max(1, int(h)))
        self._draw_decor(cairo.Context(self.decor))

    def _tiers(self):
        trunk = self.tree_h * 0.09
        out = []
        for i in range(4):
            bottom = self.ground - trunk - i * self.tree_h * 0.2
            out.append((bottom, bottom - self.tree_h * (0.3 if i == 3 else 0.34), self.tree_w / 2 * (1 - i * 0.21)))
        return out

    def _garlands(self):
        return [(b - (b - t) * 0.38, hw * 0.62, self.tree_h * 0.035) for b, t, hw in self._tiers()[:3]]

    # ---- moving on
    def step(self, dt_, w, h, sky, christmas):
        if w < 4 or h < 4:
            return
        if (w, h) != (self.w, self.h) or (self.big and christmas and self.decor is None):
            self._layout(w, h)
        self.t += dt_
        u, r = self._u(), self._r
        raining = sky is not None and sky[0] in (RAIN, THUNDER)
        snowing = (sky is not None and sky[0] == SNOW) or (christmas and not raining)
        windy = sky is not None and sky[1]
        area = w * h / (1920 * 1080) if self.big else w / (200 * u)
        for c in self.clouds:
            c[0] += (c[3] + (45 * u if windy else 0)) * dt_
            if c[0] - c[2] * 4 > w:
                c[0] = -c[2] * 4
        want = round(((200 if sky and sky[0] == SNOW else 120) if self.big else (16 if sky and sky[0] == SNOW else 11)) * area) if snowing else 0
        while len(self.flakes) < want:
            self.flakes.append([r(0, w), r(-h, 0), r(0.3, 1), r(0, 6.28)])
        speed = 1 if self.big else 0.45
        for f in list(self.flakes):
            f[0] += (math.sin(self.t * 0.9 + f[3]) * 22 * f[2] + (-90 * f[2] if windy else 0)) * u * dt_
            f[1] += (24 + 70 * f[2]) * u * speed * dt_
            if f[1] > h + 10 or f[0] < -20 or f[0] > w + 20:
                if len(self.flakes) > want:
                    self.flakes.remove(f); continue
                f[1], f[0] = r(-30, -5) * u, r(0, w + (200 * u if windy else 0))
        want = round((230 if self.big else 10) * area) if raining else 0
        while len(self.drops) < want:
            k = 1 if self.big else 0.25
            self.drops.append([r(0, w + 200 * u), r(-h, 0) if self.big else r(-h * 0.4, h), (r(-420, -320) if windy else r(-140, -90)) * u * k,
                               r(1000, 1250) * u * (1 if self.big else 0.18)])
        for d in list(self.drops):
            d[0] += d[2] * dt_; d[1] += d[3] * dt_
            if d[1] > h * (0.955 if self.big else 1.05):
                if self.big and len(self.splashes) < 60 and self.rng.random() < 0.5:
                    self.splashes.append([d[0], h * r(0.955, 0.99), 0.0])
                if len(self.drops) > want:
                    self.drops.remove(d); continue
                # (in the small pill they start just above it, or they'd spend most of their time out of sight)
                d[1], d[0] = (r(-60, -10) * u if self.big else r(-h * 0.4, 0)), r(0, w + 300 * u)
        for s in list(self.splashes):
            s[2] += dt_
            if s[2] > 0.3:
                self.splashes.remove(s)
        want = (14 if self.big else 2) if windy else 0
        while len(self.streaks) < want:
            k = 1 if self.big else 0.18
            self.streaks.append([r(-w, 0), r(0.05, 0.9) * h, r(140, 320) * u * (1 if self.big else 0.6), r(700, 1000) * u * k])
        for s in list(self.streaks):
            s[0] += s[3] * dt_
            if s[0] - s[2] > w:
                if len(self.streaks) > want:
                    self.streaks.remove(s); continue
                s[0], s[1] = r(-400, -50) * u, r(0.05, 0.9) * h
        if sky and sky[0] == THUNDER and time.time() >= self.next_flash:
            self.flash_until, self.next_flash = time.time() + 0.26, time.time() + r(5, 11)
            if self.big:
                pts, x, y = [], r(w * 0.2, w * 0.8), 0
                while y < h * 0.45:
                    pts.append((x, y)); x += r(-40, 40) * u; y += r(30, 60) * u
                self.bolt = pts

    # ---- drawing
    def draw(self, cr, sky, christmas, new_year):
        w, h, u, t = self.w, self.h, self._u(), self.t
        if w < 4:
            return
        if sky:
            kind, windy, f, night = sky
            x = w * (0.06 if self.big else 0.05) + w * (0.88 if self.big else 0.9) * f
            y = h * 0.46 - math.sin(f * math.pi) * h * 0.26 if self.big else h * 0.8 - math.sin(f * math.pi) * h * 0.52
            body = kind in (CLEAR, PARTLY, CLOUDY)
            if night:
                if kind in (CLEAR, PARTLY):
                    for sx, sy, sr, ph in self.stars:
                        cr.set_source_rgba(1, 1, 1, 0.35 + 0.35 * math.sin(t * (0.8 + sr) + ph))
                        cr.arc(sx, sy, sr, 0, 2 * math.pi); cr.fill()
                if body:
                    self._moon(cr, x, y, h * 0.036 if self.big else 4.4 * u, 0.55 if kind == CLOUDY else 1)
            elif body:
                self._sun(cr, x, y, f, 0.5 if kind == CLOUDY else 1, h / 115 if self.big else u, h * 0.46 if self.big else h)
            n = {PARTLY: 3, CLOUDY: 5, RAIN: 5, THUNDER: 5, SNOW: 5}.get(kind, 0)
            src = (CLOUD_DARK if kind in (RAIN, THUNDER) else CLOUD_LIGHT) if self.big else (CLOUD_DARK_S if kind in (RAIN, THUNDER) else CLOUD_LIGHT_S)
            for cx, cy, sz, _ in self.clouds[:min(n, 5 if self.big else 3)]:
                for dx, dy, rx, ry in ((0, 0, 2.2, 1), (1.4, .25, 1.7, .8), (-1.5, .3, 1.5, .7), (.4, -.45, 1.3, .75)):
                    _oval(cr, cx + sz * dx, cy + sz * dy, sz * rx, sz * ry, src)
            if kind == FOG:
                for i in range(5 if self.big else 3):
                    span = w * 1.6
                    fx = (t * (14 + i * 6) * u + i * span / 5) % span - w * 0.3
                    _oval(cr, fx, h * (0.25 + 0.14 * i) * (1 if self.big else 1.4), w * 0.32, h * 0.06 if self.big else h * 0.12, CLOUD_LIGHT)
            if time.time() < self.flash_until:
                left = (self.flash_until - time.time()) / 0.26
                cr.set_source_rgba(1, 1, 1, 0.16 * left); cr.rectangle(0, 0, w, h); cr.fill()
                if self.bolt:
                    for col, wd in (((.78, .85, 1, .3 * left), 9 * u), ((1, 1, 1, .95 * left), 2.4 * u)):
                        cr.set_source_rgba(*col); cr.set_line_width(wd)
                        cr.move_to(*self.bolt[0])
                        for p in self.bolt[1:]:
                            cr.line_to(*p)
                        cr.stroke()
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_source_rgba(.66, .8, .96, .4 if self.big else .6); cr.set_line_width(1.3 * u if self.big else 1.1)
        for d in self.drops:
            cr.move_to(d[0], d[1]); cr.line_to(d[0] - d[2] * 0.022, d[1] - d[3] * 0.022)
        cr.stroke()
        for sx, sy, age in self.splashes:
            q = age / 0.3
            cr.set_source_rgba(.77, .86, .97, .45 * (1 - q)); cr.set_line_width(u)
            cr.save(); cr.translate(sx, sy); cr.scale((3 + 9 * q) * u, (1 + 2.5 * q) * u); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore(); cr.stroke()
        cr.set_source_rgba(.86, .9, .95, .13); cr.set_line_width(1.3 * u if self.big else 0.7)
        for s in self.streaks:
            cr.move_to(s[0] - s[2], s[1]); cr.line_to(s[0], s[1])
        cr.stroke()
        if self.big and christmas and self.decor is not None:
            cr.set_source_surface(self.decor, 0, 0); cr.paint()
            cr.set_source_rgb(.11, .23, .15); cr.set_line_width(2.2 * u)
            for span in self.wire:
                cr.move_to(*span[0])
                for p in span[1:]:
                    cr.line_to(*p)
                cr.stroke()
            cols = GOLDS if new_year else BULBS
            for bx, by, ci, ph in self.bulbs:
                g = 0.55 + 0.3 * math.sin(t * 2.1 - bx / u * 0.012) + 0.15 * math.sin(t * 3.3 + ph)
                c = cols[ci]
                _soft(cr, bx, by + 9 * u, (15 + 13 * g) * u, c, 0.55 * g)
                cr.set_source_rgb(.14, .16, .15); cr.rectangle(bx - 2.6 * u, by, 5.2 * u, 4.5 * u); cr.fill()
                cr.set_source_rgba(*c, min(1, 0.75 + 0.25 * g))
                cr.save(); cr.translate(bx, by + 9.5 * u); cr.scale(4.3 * u, 6.2 * u); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore(); cr.fill()
                cr.set_source_rgba(1, 1, 1, 0.55 * g)
                cr.save(); cr.translate(bx - 1.3 * u, by + 7.5 * u); cr.scale(1.3 * u, 1.9 * u); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore(); cr.fill()
            for lx, ly, ci, ph in self.tree_lights:
                g = 0.5 + 0.5 * math.sin(t * 2.6 + ph)
                _soft(cr, lx, ly, (9 + 6 * g) * u, cols[ci], 0.6 * g)
                cr.set_source_rgba(*cols[ci], 0.65 + 0.35 * g); cr.arc(lx, ly, 2.6 * u, 0, 2 * math.pi); cr.fill()
            _soft(cr, self.tree_x, self.star_y, self.tree_h * 0.13 * (1 + 0.12 * math.sin(t * 1.8)), (1, .84, .42), 0.55)
        for fx, fy, z, _ in self.flakes:
            rr = (1.1 + 3.6 * z) * (u if self.big else u * 0.4)
            if self.big and z > 0.7:
                _soft(cr, fx, fy, rr * 1.5, (1, 1, 1), 1)
            else:
                fade = 1 if self.big else max(0, min(1, (h - fy) / (h * 0.35)))
                cr.set_source_rgba(1, 1, 1, (0.3 + 0.6 * z) * fade); cr.arc(fx, fy, rr, 0, 2 * math.pi); cr.fill()

    def _sun(self, cr, x, y, f, dim, scale, horizon_y):
        """A white-hot core going golden at its edge, a corona, a wide bloom, faint turning beams; low in the sky it
        grows, turns orange and warms the horizon."""
        low = 1 - math.sin(max(0, min(1, f)) * math.pi)
        hot = _mix((1, .99, .95), (1, .89, .69), low)
        edge = _mix((1, .82, .29), (1, .48, .18), low)
        halo = _mix((1, .72, .25), (1, .32, .18), low)
        size = (1 + 0.18 * low) * scale
        breathe = 1 + 0.05 * math.sin(self.t * 1.7)
        if low > 0.55:
            g = _unit_glow(_mix(halo, (1, .25, .53), .25), .4 * dim, .15 * dim)
            _oval(cr, x, horizon_y, self.w * 0.32 * (low - 0.3), self.h * (0.22 if self.big else 0.75), g)
        _oval(cr, x, y, 26 * size * breathe, 26 * size * breathe, _unit_glow(halo, .16 * dim, .05 * dim))
        thick = 1 + (scale - 1) * 0.35
        for i in range(12):
            ang = self.t * 0.12 + i * math.pi / 6
            ln = (15 if i % 2 == 0 else 10) * size * (0.85 + 0.15 * math.sin(self.t * 1.3 + i * 1.7))
            bt = (1.8 if i % 2 == 0 else 1.2) * thick
            lg = cairo.LinearGradient(0, 0, 1, 0)
            lg.add_color_stop_rgba(0, *_mix(hot, halo, .3), .32 * dim)
            lg.add_color_stop_rgba(1, *halo, 0)
            cr.save(); cr.translate(x, y); cr.rotate(ang); cr.translate(3.5 * size, 0); cr.scale(ln, bt)
            cr.set_source(lg); cr.rectangle(0, -0.5, 1, 1); cr.fill(); cr.restore()
        corona = cairo.RadialGradient(0, 0, 0, 0, 0, 1)
        for off, col, a in ((0, _mix(hot, halo, .4), .75), (.35, halo, .42), (.7, halo, .12), (1, halo, 0)):
            corona.add_color_stop_rgba(off, *col, a * dim)
        _oval(cr, x, y, 10.5 * size * breathe, 10.5 * size * breathe, corona)
        disc = cairo.RadialGradient(-0.16, -0.2, 0, 0, 0, 1)
        for off, col, a in ((0, hot, 1), (.6, _mix(hot, edge, .5), 1), (.88, edge, 1), (1, edge, .6)):
            disc.add_color_stop_rgba(off, *col, a * dim)
        _oval(cr, x, y, 4.3 * size, 4.3 * size, disc)

    def _moon(self, cr, x, y, rad, dim):
        glow = cairo.RadialGradient(x, y, 0, x, y, rad * 5)
        glow.add_color_stop_rgba(0, .78, .82, 1, .31 * dim); glow.add_color_stop_rgba(.4, .78, .82, 1, .09 * dim); glow.add_color_stop_rgba(1, .78, .82, 1, 0)
        cr.set_source(glow); cr.arc(x, y, rad * 5, 0, 2 * math.pi); cr.fill()
        disc = cairo.RadialGradient(x - rad * .2, y - rad * .3, 0, x, y, rad * 1.25)
        disc.add_color_stop_rgba(0, .99, .99, 1, dim); disc.add_color_stop_rgba(.7, .89, .88, .95, dim); disc.add_color_stop_rgba(1, .76, .75, .85, dim)
        cr.set_source(disc); cr.arc(x, y, rad, 0, 2 * math.pi); cr.fill()
        for cx, cy, cr_ in ((-.3, -.2, .22), (.25, .15, .16), (-.05, .4, .12)):
            cr.set_source_rgba(.61, .6, .71, .25 * dim); cr.arc(x + cx * rad, y + cy * rad, cr_ * rad, 0, 2 * math.pi); cr.fill()
        days = (time.time() - 947182440) / 86400   # since a new moon (6 Jan 2000 18:14 UTC)
        phase = (days % 29.530589) / 29.530589
        lit = 1 - abs(1 - 2 * phase)
        if lit < 0.97:
            cr.save(); cr.arc(x, y, rad, 0, 2 * math.pi); cr.clip()
            cr.set_source_rgba(.04, .04, .08, .88 * dim)
            cr.arc(x + (-1 if phase < 0.5 else 1) * 2 * rad * lit, y, rad * 1.02, 0, 2 * math.pi); cr.fill()
            cr.restore()

    def _draw_decor(self, cr):
        w, h, u, g = self.w, self.h, self._u(), self.tree_h
        tx = self.tree_x
        # snowbank
        cr.move_to(0, h); cr.line_to(0, h * 0.955)
        for i in range(1, 13):
            x = w * i / 12
            cx, cy = x - w / 24, h * (0.935 + 0.012 * math.sin(i * 1.7))
            ex, ey = x, h * (0.952 + 0.008 * math.cos(i * 2.3))
            x0, y0 = cr.get_current_point()
            cr.curve_to(x0 + 2 / 3 * (cx - x0), y0 + 2 / 3 * (cy - y0), ex + 2 / 3 * (cx - ex), ey + 2 / 3 * (cy - ey), ex, ey)
        cr.line_to(w, h); cr.close_path()
        lg = cairo.LinearGradient(0, h * 0.93, 0, h)
        lg.add_color_stop_rgba(0, .96, .97, 1, .95); lg.add_color_stop_rgba(1, .79, .83, .93, .78)
        cr.set_source(lg); cr.fill()
        # trunk
        trunk = self.tree_h * 0.09
        cr.set_source_rgb(.36, .2, .1)
        cr.rectangle(tx - self.tree_w * 0.06, self.ground - trunk - 4 * u, self.tree_w * 0.12, trunk + 6 * u); cr.fill()

        def gift(x, gw, gh, box, ribbon):
            top = self.ground - gh + 2 * u
            grad = cairo.LinearGradient(0, top, 0, top + gh)
            grad.add_color_stop_rgb(0, *box); grad.add_color_stop_rgb(1, *(c * 0.7 for c in box))
            cr.set_source(grad); cr.rectangle(x, top, gw, gh); cr.fill()
            cr.set_source_rgb(*ribbon)
            cr.rectangle(x + gw / 2 - gw * 0.08, top, gw * 0.16, gh); cr.fill()
            cr.rectangle(x, top + gh * 0.38, gw, gh * 0.14); cr.fill()
            cr.set_line_width(3 * u)
            for sx in (-1, 1):
                cr.save(); cr.translate(x + gw / 2 + sx * gw * 0.12, top - 4 * u); cr.scale(gw * 0.12, 5 * u); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore(); cr.stroke()
        gift(tx - self.tree_w * 0.52, g * 0.16, g * 0.13, (.85, .16, .24), (1, .84, .42))
        gift(tx + self.tree_w * 0.14, g * 0.19, g * 0.11, (.18, .49, .88), (.96, .96, 1))
        gift(tx + self.tree_w * 0.36, g * 0.12, g * 0.16, (.18, .63, .36), (1, .31, .56))

        def quad(x0, y0, cx, cy, ex, ey):
            cr.curve_to(x0 + 2 / 3 * (cx - x0), y0 + 2 / 3 * (cy - y0), ex + 2 / 3 * (cx - ex), ey + 2 / 3 * (cy - ey), ex, ey)
        for bottom, top, half in self._tiers():
            cr.move_to(tx, top)
            quad(tx, top, tx + half * .45, top + (bottom - top) * .55, tx + half, bottom)
            quad(tx + half, bottom, tx, bottom + (bottom - top) * .14, tx - half, bottom)
            quad(tx - half, bottom, tx - half * .45, top + (bottom - top) * .55, tx, top)
            cr.close_path()
            grad = cairo.LinearGradient(tx - half, top, tx + half, bottom)
            grad.add_color_stop_rgb(0, .18, .6, .33); grad.add_color_stop_rgb(1, .04, .24, .13)
            cr.set_source(grad); cr.fill()
            cr.set_source_rgba(.96, .97, 1, .85); cr.set_line_width(max(3, g * 0.014)); cr.set_line_cap(cairo.LINE_CAP_ROUND)
            cr.move_to(tx - half * .98, bottom - 1); quad(tx - half * .98, bottom - 1, tx, bottom + (bottom - top) * .14, tx + half * .98, bottom - 1); cr.stroke()
        cr.set_source_rgba(1, .82, .42, .82); cr.set_line_width(2.2 * u)
        for y0, hw, sg in self._garlands():
            cr.move_to(tx - hw, y0); quad(tx - hw, y0, tx, y0 + sg * 2, tx + hw, y0); cr.stroke()
        rr = random.Random(7)
        balls = [(.88, .17, .24), (1, .76, .23), (.25, .55, 1), (.78, .3, 1), (.96, .96, 1)]
        for bottom, top, half in self._tiers():
            for i in range(4):
                q = (i + .5) / 4
                by = bottom - (bottom - top) * (.12 + rr.random() * .12)
                spread = half * .8 * (1 - (bottom - by) / (bottom - top))
                bx = tx - spread + 2 * spread * q
                col = balls[rr.randrange(5)]
                rad = g * 0.022
                grad = cairo.RadialGradient(bx - rad * .3, by - rad * .4, 0, bx, by, rad * 1.3)
                grad.add_color_stop_rgb(0, *_mix(col, (1, 1, 1), .25)); grad.add_color_stop_rgb(1, *col)
                cr.set_source(grad); cr.arc(bx, by, rad, 0, 2 * math.pi); cr.fill()
                cr.set_source_rgba(1, 1, 1, .8); cr.arc(bx - rad * .35, by - rad * .35, rad * .25, 0, 2 * math.pi); cr.fill()
        sr = g * 0.055
        for i in range(10):
            ang = -math.pi / 2 + i * math.pi / 5
            rad = sr if i % 2 == 0 else sr * .45
            (cr.move_to if i == 0 else cr.line_to)(tx + math.cos(ang) * rad, self.star_y + math.sin(ang) * rad)
        cr.close_path()
        grad = cairo.RadialGradient(tx, self.star_y, 0, tx, self.star_y, sr)
        grad.add_color_stop_rgb(0, 1, .96, .78); grad.add_color_stop_rgb(1, 1, .72, .18)
        cr.set_source(grad); cr.fill()


class Fireworks(Gtk.Window):
    """Fireworks bursting out of the island (New Year): a click-through window that closes itself."""

    COLORS = [(1, .25, .53), (1, .77, .18), (.25, .84, 1), (.48, .42, 1), (.36, .9, .54), (1, .54, .17), (1, 1, 1)]

    def __init__(self, center_x, top_y, seconds):
        super().__init__(type=Gtk.WindowType.POPUP)
        self.w, self.h = 940, 540
        self.set_app_paintable(True)
        visual = self.get_screen().get_rgba_visual()
        if visual:
            self.set_visual(visual)
        self.set_default_size(self.w, self.h)
        self.move(int(center_x - self.w / 2), int(top_y))
        self.seconds, self.ps, self.rng = seconds, [], random.Random()
        self.start = self.last = time.monotonic()
        self.next_rocket = 0
        area = Gtk.DrawingArea()
        area.connect("draw", self._draw)
        self.add(area)
        self.show_all()
        try:
            import cairo as _c
            self.input_shape_combine_region(_c.Region())   # clicks go straight through
        except Exception:  # noqa: BLE001
            pass
        GLib.timeout_add(42, self._tick)

    def _r(self, a, b):
        return a + self.rng.random() * (b - a)

    def _tick(self):
        now = time.monotonic()
        dt_, self.last = min(0.06, now - self.last), now
        t = now - self.start
        fx, fy = self.w / 2, 6
        if t < self.seconds and t >= self.next_rocket:
            for _ in range(2 if self.rng.random() < 0.35 else 1):
                ang, sp = self._r(.18, .82) * math.pi, self._r(300, 470)
                self.ps.append([fx, fy, math.cos(ang) * sp, math.sin(ang) * sp, 3, self._r(.55, .85), (1, .94, .78), True, 0, 0.0])
            self.next_rocket = t + self._r(.28, .55)
        out = []
        for p in self.ps:
            p[9] += dt_
            if p[7]:
                p[2] *= 1 - 1.2 * dt_; p[3] *= 1 - 1.2 * dt_
                if p[9] >= p[5]:
                    c1, c2 = self.rng.choice(self.COLORS), self.rng.choice(self.COLORS)
                    n = self.rng.randrange(64, 92)
                    for i in range(n):
                        ang, sp = math.pi * 2 * i / n + self._r(-.05, .05), self._r(100, 250)
                        out.append([p[0], p[1], math.cos(ang) * sp, math.sin(ang) * sp, self._r(2.4, 3.9), self._r(1.2, 1.8), c2 if i % 3 == 0 else c1, False, self._r(0, 6.28), 0.0])
                    continue
            else:
                p[3] += 120 * dt_; p[2] *= 1 - .9 * dt_; p[3] *= 1 - .9 * dt_
            p[0] += p[2] * dt_; p[1] += p[3] * dt_
            if p[9] < p[5] and p[1] < self.h + 20:
                out.append(p)
        self.ps = out
        self.queue_draw()
        if t >= self.seconds and not self.ps:
            self.destroy()
            return False
        return True

    def _draw(self, w, cr):
        cr.set_operator(cairo.OPERATOR_SOURCE); cr.set_source_rgba(0, 0, 0, 0); cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        for x, y, vx, vy, size, life, col, rocket, ph, age in self.ps:
            a = max(0, min(1, (life - age) / 0.6))
            if rocket:
                cr.set_source_rgba(1, 1, 1, 1); cr.arc(x, y, 2.6, 0, 2 * math.pi); cr.fill()
                for q in (1, 2, 3):
                    cr.set_source_rgba(*col, .25 * (4 - q)); cr.arc(x - vx * .018 * q, y - vy * .018 * q, 1.6, 0, 2 * math.pi); cr.fill()
            else:
                tw = .55 + .45 * math.sin(age * 40 + ph) if age > life * .6 else 1
                cr.set_source_rgba(*col, a * tw * .45); cr.arc(x - vx * .035, y - vy * .035, size * .42, 0, 2 * math.pi); cr.fill()
                cr.set_source_rgba(*col, a * tw); cr.arc(x, y, size * .6, 0, 2 * math.pi); cr.fill()
        return True
