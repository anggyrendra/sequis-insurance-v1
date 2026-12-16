#!/usr/bin/env python3
"""
Renders docs/architecture.svg and docs/architecture.png from a single geometry definition.

The two outputs are generated from the same primitives so the SVG (crisp, scalable, embedded in
docs/architecture.md) and the PNG (for slides and pull-request previews) can never drift apart.

Usage:
    python3 docs/render-architecture.py

Requires Pillow for the PNG output (`pip install pillow`). The SVG needs no dependencies.
"""

from __future__ import annotations

import html
import os
from dataclasses import dataclass
from typing import List, Sequence, Tuple

from PIL import Image, ImageDraw, ImageFont

# ---------------------------------------------------------------------------------------------
# Canvas
# ---------------------------------------------------------------------------------------------

WIDTH = 1400
HEIGHT = 1180
SCALE = 2  # supersample the PNG so text stays sharp when scaled

BG = "#ffffff"
INK = "#0f172a"
MUTED = "#5b6b84"
FAINT = "#94a3b8"
RULE = "#dbe3ee"
PANEL = "#f8fafc"

FONT_STACK = "DejaVu Sans, Liberation Sans, Helvetica, Arial, sans-serif"
FONT_DIR = "/usr/share/fonts/truetype/dejavu"

# ---------------------------------------------------------------------------------------------
# Palette per architectural layer
# ---------------------------------------------------------------------------------------------

LAYERS = {
    "api": ("#2563eb", "#eff6ff"),
    "app": ("#7c3aed", "#f5f3ff"),
    "infra": ("#0891b2", "#ecfeff"),
    "domain": ("#059669", "#ecfdf5"),
}


# ---------------------------------------------------------------------------------------------
# Primitive recording
# ---------------------------------------------------------------------------------------------


@dataclass
class Rect:
    x: float
    y: float
    w: float
    h: float
    fill: str
    stroke: str
    radius: float = 14
    stroke_width: float = 2
    dash: bool = False


@dataclass
class Text:
    x: float
    y: float
    value: str
    size: float
    color: str
    weight: str = "normal"
    anchor: str = "ls"  # ls | ms | rs


@dataclass
class Line:
    points: Sequence[Tuple[float, float]]
    color: str
    width: float = 2
    dash: bool = False


@dataclass
class ArrowHead:
    tip: Tuple[float, float]
    direction: str  # up | down | left | right
    color: str
    size: float = 9


Primitive = object


class Scene:
    def __init__(self) -> None:
        self.items: List[Primitive] = []

    def rect(self, *args, **kwargs) -> None:
        self.items.append(Rect(*args, **kwargs))

    def text(self, *args, **kwargs) -> None:
        self.items.append(Text(*args, **kwargs))

    def line(self, *args, **kwargs) -> None:
        self.items.append(Line(*args, **kwargs))

    def arrow(self, tip, direction, color, size=9) -> None:
        self.items.append(ArrowHead(tip, direction, color, size))

    def arrow_line(self, points, color, width=2, dash=False, direction="down") -> None:
        """Draw an orthogonal polyline plus a filled head at the last point."""
        self.line(points, color, width, dash)
        self.arrow(points[-1], direction, color)


# ---------------------------------------------------------------------------------------------
# Geometry
# ---------------------------------------------------------------------------------------------

API = (340, 140, 720, 150)
APP = (100, 350, 520, 160)
INFRA = (780, 350, 520, 160)
DOMAIN = (100, 580, 1200, 160)

PIPELINE_PANEL = (60, 860, 1280, 280)
PIPELINE_COLUMNS = (130, 530, 930)
PIPELINE_BOX_W = 340
PIPELINE_BOX_H = 56
PIPELINE_ROWS = (915, 990, 1065)


def build_scene() -> Scene:
    s = Scene()

    # ---- title -------------------------------------------------------------------------------
    s.text(60, 62, "Sequis Insurance Application Management System", 32, INK, "bold")
    s.text(60, 96, "Clean Architecture — dependencies point inward, the domain depends on nothing",
           17, MUTED)

    # ---- layer boxes -------------------------------------------------------------------------
    draw_layer(
        s,
        API,
        "api",
        "Sequis.Insurance.Api",
        [
            "Controllers · Middleware · Validation filter · Swagger",
            "Rate limiting · Authentication / authorization · wwwroot dashboard",
            "Composition root — the only project that references every other layer",
        ],
    )
    draw_layer(
        s,
        APP,
        "app",
        "Sequis.Insurance.Application",
        [
            "AuthService · ApplicationService · ImageService",
            "DashboardService · DTOs · FluentValidation",
            "PasswordPolicy · abstractions the outer layers implement",
        ],
    )
    draw_layer(
        s,
        INFRA,
        "infra",
        "Sequis.Insurance.Infrastructure",
        [
            "EF Core DbContext · configurations · migrations",
            "Repositories · unit of work · PBKDF2 hasher",
            "JWT service · in-house PNG/JPEG decoder · clock",
        ],
    )
    draw_layer(
        s,
        DOMAIN,
        "domain",
        "Sequis.Insurance.Domain",
        [
            "InsuranceApplication · ApplicationImage · User · RefreshToken",
            "ApplicationStatus + ApplicationStatusTransitions (the state machine)",
            "Typed exceptions — zero PackageReference entries",
        ],
    )

    # ---- dependency arrows -------------------------------------------------------------------
    # Api -> Application and Api -> Infrastructure (composition root)
    s.arrow_line([(360, 290), (360, 350)], MUTED, 2, direction="down")
    s.text(372, 326, "depends on", 12, FAINT)

    s.arrow_line([(1040, 290), (1040, 350)], MUTED, 2, direction="down")
    s.text(1052, 326, "depends on", 12, FAINT)

    # Application -> Domain and Infrastructure -> Domain
    s.arrow_line([(360, 510), (360, 580)], MUTED, 2, direction="down")
    s.text(372, 552, "depends on", 12, FAINT)

    s.arrow_line([(1040, 510), (1040, 580)], MUTED, 2, direction="down")
    s.text(1052, 552, "depends on", 12, FAINT)

    # Infrastructure -> Application (implements the declared abstractions)
    s.arrow_line([(780, 445), (620, 445)], "#0891b2", 2, dash=True, direction="left")
    s.text(700, 432, "implements", 12, "#0e7490", "bold", "ms")

    # ---- legend ------------------------------------------------------------------------------
    legend_y = 786
    s.line([(100, legend_y), (160, legend_y)], MUTED, 2)
    s.text(172, legend_y + 5, "compile-time reference", 13, MUTED)

    s.line([(480, legend_y), (540, legend_y)], "#0891b2", 2, dash=True)
    s.text(552, legend_y + 5, "implements interfaces declared in the target layer", 13, MUTED)

    s.text(1000, legend_y + 5, "Domain has no outbound dependencies", 13, "#047857", "bold")

    # ---- request pipeline --------------------------------------------------------------------
    px, py, pw, ph = PIPELINE_PANEL
    s.rect(px, py, pw, ph, PANEL, RULE, radius=18, stroke_width=2)
    s.text(px + 40, py + 36, "Request pipeline — one request, top to bottom", 18, INK, "bold")

    boxes = {
        "client": (PIPELINE_COLUMNS[0], PIPELINE_ROWS[0], "Client"),
        "ratelimit": (PIPELINE_COLUMNS[1], PIPELINE_ROWS[0], "Rate limiter"),
        "authn": (PIPELINE_COLUMNS[2], PIPELINE_ROWS[0], "Authentication / Authorization"),
        "controller": (PIPELINE_COLUMNS[2], PIPELINE_ROWS[1], "Controller"),
        "validator": (PIPELINE_COLUMNS[1], PIPELINE_ROWS[1], "FluentValidation"),
        "service": (PIPELINE_COLUMNS[0], PIPELINE_ROWS[1], "Application service"),
        "repo": (PIPELINE_COLUMNS[0], PIPELINE_ROWS[2], "Repository"),
        "ef": (PIPELINE_COLUMNS[1], PIPELINE_ROWS[2], "EF Core / Npgsql"),
        "pg": (PIPELINE_COLUMNS[2], PIPELINE_ROWS[2], "PostgreSQL"),
    }

    for _, (bx, by, label) in boxes.items():
        s.rect(bx, by, PIPELINE_BOX_W, PIPELINE_BOX_H, "#ffffff", "#c7d2e3", radius=10, stroke_width=1.5)
        s.text(bx + PIPELINE_BOX_W / 2, by + PIPELINE_BOX_H / 2 + 5, label, 14, INK, "bold", "ms")

    def right_of(key: str) -> Tuple[float, float]:
        bx, by, _ = boxes[key]
        return bx + PIPELINE_BOX_W, by + PIPELINE_BOX_H / 2

    def left_of(key: str) -> Tuple[float, float]:
        bx, by, _ = boxes[key]
        return bx, by + PIPELINE_BOX_H / 2

    def bottom_of(key: str) -> Tuple[float, float]:
        bx, by, _ = boxes[key]
        return bx + PIPELINE_BOX_W / 2, by + PIPELINE_BOX_H

    def top_of(key: str) -> Tuple[float, float]:
        bx, by, _ = boxes[key]
        return bx + PIPELINE_BOX_W / 2, by

    def hop(a, b, direction: str, gap: float = 22) -> None:
        (ax, ay), (bx, by) = a, b
        if direction == "right":
            s.arrow_line([(ax, ay), (ax + gap, ay)], FAINT, 2, direction="right")
        elif direction == "left":
            s.arrow_line([(ax, ay), (ax - gap, ay)], FAINT, 2, direction="left")
        elif direction == "down":
            s.arrow_line([(ax, ay), (ax, ay + gap)], FAINT, 2, direction="down")

    # row 1, left to right
    hop(right_of("client"), left_of("ratelimit"), "right")
    hop(right_of("ratelimit"), left_of("authn"), "right")

    # row 1 -> row 2 (right column)
    hop(bottom_of("authn"), top_of("controller"), "down", gap=19)

    # row 2, right to left
    hop(left_of("controller"), right_of("validator"), "left")
    hop(left_of("validator"), right_of("service"), "left")

    # row 2 -> row 3 (left column)
    hop(bottom_of("service"), top_of("repo"), "down", gap=19)

    # row 3, left to right
    hop(right_of("repo"), left_of("ef"), "right")
    hop(right_of("ef"), left_of("pg"), "right")

    return s


def draw_layer(s: Scene, box, key: str, title: str, lines: Sequence[str]) -> None:
    x, y, w, h = box
    accent, tint = LAYERS[key]

    s.rect(x, y, w, h, tint, accent, radius=16, stroke_width=2)
    # accent strip on the left edge
    s.rect(x, y + 16, 6, h - 32, accent, accent, radius=3, stroke_width=0)

    s.text(x + 28, y + 38, title, 21, accent, "bold")

    for index, line in enumerate(lines):
        s.text(x + 28, y + 70 + index * 24, line, 14.5, MUTED)


# ---------------------------------------------------------------------------------------------
# SVG backend
# ---------------------------------------------------------------------------------------------


def render_svg(scene: Scene, path: str) -> None:
    out: List[str] = []
    out.append(
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{WIDTH}" height="{HEIGHT}" '
        f'viewBox="0 0 {WIDTH} {HEIGHT}" role="img" '
        f'aria-label="Sequis Insurance Clean Architecture diagram">'
    )
    out.append(f"<title>Sequis Insurance — Clean Architecture</title>")
    out.append(f'<rect width="{WIDTH}" height="{HEIGHT}" fill="{BG}"/>')

    for item in scene.items:
        if isinstance(item, Rect):
            dash = ' stroke-dasharray="6 5"' if item.dash else ""
            stroke = "none" if item.stroke_width == 0 else item.stroke
            out.append(
                f'<rect x="{item.x}" y="{item.y}" width="{item.w}" height="{item.h}" '
                f'rx="{item.radius}" ry="{item.radius}" fill="{item.fill}" stroke="{stroke}" '
                f'stroke-width="{item.stroke_width}"{dash}/>'
            )
        elif isinstance(item, Line):
            points = " ".join(f"{x},{y}" for x, y in item.points)
            dash = ' stroke-dasharray="7 5"' if item.dash else ""
            out.append(
                f'<polyline points="{points}" fill="none" stroke="{item.color}" '
                f'stroke-width="{item.width}" stroke-linecap="round" '
                f'stroke-linejoin="round"{dash}/>'
            )
        elif isinstance(item, ArrowHead):
            for point in triangle(item.tip, item.direction, item.size):
                pass
            pts = " ".join(f"{x},{y}" for x, y in triangle(item.tip, item.direction, item.size))
            out.append(f'<polygon points="{pts}" fill="{item.color}"/>')
        elif isinstance(item, Text):
            anchor = {"ls": "start", "ms": "middle", "rs": "end"}[item.anchor]
            out.append(
                f'<text x="{item.x}" y="{item.y}" font-family="{FONT_STACK}" '
                f'font-size="{item.size}" font-weight="{item.weight}" fill="{item.color}" '
                f'text-anchor="{anchor}">{html.escape(item.value)}</text>'
            )

    out.append("</svg>")

    with open(path, "w", encoding="utf-8") as handle:
        handle.write("\n".join(out))


def triangle(tip, direction: str, size: float):
    x, y = tip
    half = size * 0.55
    if direction == "down":
        return [(x, y), (x - half, y - size), (x + half, y - size)]
    if direction == "up":
        return [(x, y), (x - half, y + size), (x + half, y + size)]
    if direction == "right":
        return [(x, y), (x - size, y - half), (x - size, y + half)]
    return [(x, y), (x + size, y - half), (x + size, y + half)]


# ---------------------------------------------------------------------------------------------
# PNG backend
# ---------------------------------------------------------------------------------------------

_font_cache: dict = {}


def load_font(size: float, weight: str):
    key = (round(size * SCALE), weight)
    if key not in _font_cache:
        name = "DejaVuSans-Bold.ttf" if weight == "bold" else "DejaVuSans.ttf"
        _font_cache[key] = ImageFont.truetype(os.path.join(FONT_DIR, name), key[0])
    return _font_cache[key]


def render_png(scene: Scene, path: str) -> None:
    image = Image.new("RGB", (WIDTH * SCALE, HEIGHT * SCALE), BG)
    draw = ImageDraw.Draw(image)

    def sc(value: float) -> float:
        return value * SCALE

    for item in scene.items:
        if isinstance(item, Rect):
            box = [sc(item.x), sc(item.y), sc(item.x + item.w), sc(item.y + item.h)]
            if item.stroke_width == 0:
                draw.rounded_rectangle(box, radius=sc(item.radius), fill=item.fill)
            else:
                draw.rounded_rectangle(
                    box,
                    radius=sc(item.radius),
                    fill=item.fill,
                    outline=item.stroke,
                    width=max(1, int(round(sc(item.stroke_width)))),
                )
        elif isinstance(item, Line):
            points = [(sc(x), sc(y)) for x, y in item.points]
            width = max(1, int(round(sc(item.width))))
            if item.dash:
                draw_dashed(draw, points, item.color, width)
            else:
                draw.line(points, fill=item.color, width=width, joint="curve")
        elif isinstance(item, ArrowHead):
            points = [(sc(x), sc(y)) for x, y in triangle(item.tip, item.direction, item.size)]
            draw.polygon(points, fill=item.color)
        elif isinstance(item, Text):
            font = load_font(item.size, item.weight)
            draw.text((sc(item.x), sc(item.y)), item.value, font=font, fill=item.color, anchor=item.anchor)

    image = image.resize((WIDTH, HEIGHT), Image.LANCZOS)
    image.save(path, "PNG", optimize=True)


def draw_dashed(draw, points, color, width, dash=7, gap=5) -> None:
    for (x1, y1), (x2, y2) in zip(points, points[1:]):
        length = ((x2 - x1) ** 2 + (y2 - y1) ** 2) ** 0.5
        if length == 0:
            continue
        dx, dy = (x2 - x1) / length, (y2 - y1) / length
        travelled = 0.0
        while travelled < length:
            segment = min(dash, length - travelled)
            start = (x1 + dx * travelled, y1 + dy * travelled)
            end = (x1 + dx * (travelled + segment), y1 + dy * (travelled + segment))
            draw.line([start, end], fill=color, width=width)
            travelled += dash + gap


# ---------------------------------------------------------------------------------------------
# Entry point
# ---------------------------------------------------------------------------------------------


def main() -> None:
    here = os.path.dirname(os.path.abspath(__file__))
    scene = build_scene()

    svg_path = os.path.join(here, "architecture.svg")
    png_path = os.path.join(here, "architecture.png")

    render_svg(scene, svg_path)
    render_png(scene, png_path)

    print(f"wrote {svg_path} ({os.path.getsize(svg_path)} bytes)")
    print(f"wrote {png_path} ({os.path.getsize(png_path)} bytes)")


if __name__ == "__main__":
    main()
