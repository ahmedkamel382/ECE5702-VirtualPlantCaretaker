#!/usr/bin/env python3
"""
AASTMT ECE5702 — Virtual Plant Caretaker (Topic 02)
Generates polished 12-slide Widescreen (16:9, 13.333 x 7.5 in) technical presentation (Presentation.pptx)
with single-source-of-truth metrics, crisp architecture diagram, and high-DPI screenshots & IEEE plots.
"""
from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from pptx import Presentation
from pptx.util import Inches, Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.enum.shapes import MSO_SHAPE

REPO_ROOT = Path(__file__).resolve().parent.parent
PLOTS_DIR = REPO_ROOT / "Results" / "plots"
SHOTS_DIR = REPO_ROOT / "Deliverables_Package" / "FullHD_Screenshots"
QA_DIR = REPO_ROOT / "Unity_Project" / "Logs" / "SlideQA"
QA_DIR.mkdir(parents=True, exist_ok=True)

# Botanical Palette
C_FOREST = RGBColor(0x0D, 0x25, 0x1F)
C_FOREST_CARD = RGBColor(0x14, 0x36, 0x2D)
C_EMERALD = RGBColor(0x37, 0xB9, 0x82)
C_EMERALD_DARK = RGBColor(0x1D, 0x6F, 0x4E)
C_TERRACOTTA = RGBColor(0xCA, 0x79, 0x53)
C_AMBER = RGBColor(0xE6, 0xAA, 0x48)
C_CREAM = RGBColor(0xF6, 0xF8, 0xF5)
C_WHITE = RGBColor(0xFF, 0xFF, 0xFF)
C_IVORY = RGBColor(0xF5, 0xF7, 0xEF)
C_SAGE = RGBColor(0xA6, 0xCD, 0xB4)
C_INK = RGBColor(0x16, 0x26, 0x21)
C_MUTED = RGBColor(0x47, 0x5D, 0x55)
C_BORDER = RGBColor(0xCF, 0xDD, 0xD6)


def build_architecture_diagram(out_path: Path) -> Path:
    """Render a crisp 2400x1050 5-member subsystem data-flow diagram PNG."""
    W, H = 2400, 1020
    im = Image.new("RGB", (W, H), (246, 248, 245))
    d = ImageDraw.Draw(im)

    def load_font(name: str, sz: int):
        for p in [f"C:/Windows/Fonts/{name}", "C:/Windows/Fonts/segoeui.ttf"]:
            try:
                return ImageFont.truetype(p, sz)
            except Exception:
                pass
        return ImageFont.load_default()

    f_hdr = load_font("segoeuib.ttf", 34)
    f_sub = load_font("segoeuib.ttf", 25)
    f_body = load_font("segoeui.ttf", 23)
    f_lbl = load_font("segoeuib.ttf", 22)

    boxes = [
        ("M1: PHYSIOLOGY ENGINE", "Roaa Ahmed Omran (221005006)",
         ["• 5-Var Coupled ODE (M, L, N, H, G)", "• Sub-stepped RK4 / Euler (h_max=0.05s)", "• 3 Species Assets + 6-State Hysteresis FSM", "• Atomic JSON Save/Load (8/8 PASS)"],
         (70, 90, 740, 440), (29, 111, 78)),
        ("M4: ENVIRONMENT & AUDIO", "Hazem Taha (221006723)",
         ["• 24h Solar/Lunar Arc & 3 Weather Modes", "• Overhead Forward+ Grow Lamp (+0.58 L)", "• MPB-Safe PBR Soil Wetness & Dust Motes", "• 44.1 kHz Equal-Power Spatial 3D Audio"],
         (70, 560, 740, 910), (45, 104, 122)),
        ("M2: PROCEDURAL GEOMETRY", "Ahmed Khalid (231005397)",
         ["• 100% Procedural C# Meshes (Zero Assets)", "• Herb / Succulent / Orchid Silhouettes", "• Quaternion Tubes + LOD0–2 (64–86% Red.)", "• 4-Pass URP 17.7 Forward+ Wind Shader"],
         (865, 90, 1535, 440), (55, 150, 105)),
        ("M3: INTERACTION & CAMERA", "Omar Abdel Nasser (221006892)",
         ["• New Input System 3D Raycast Care Tools", "• Stage Guard, Cooldown & UI Guard (14/14)", "• Procedural Water / Sparkle / Leaf VFX", "• Damped Overview & Close-Up Orbit Cam"],
         (865, 560, 1535, 910), (202, 121, 83)),
        ("M5: EVALUATION, SPLIT VIEW & HUD", "Bassel Adel (221004095)",
         ["• Controlled Baseline & Lecture-6 Split View", "• Responsive Full HD HUD & Main Menu", "• 30/30 Scientific Suite & Euler vs RK4", "• 18-Run DX11 Scaling (>246 FPS @ 9p)", "• 12 One-Command IEEE Publication Plots"],
         (1660, 220, 2330, 780), (13, 37, 31)),
    ]

    for title, author, bullets, (x1, y1, x2, y2), hdr_col in boxes:
        d.rounded_rectangle([x1, y1, x2, y2], radius=22, fill=(255, 255, 255), outline=(190, 208, 200), width=4)
        d.rounded_rectangle([x1, y1, x2, y1 + 98], radius=22, fill=hdr_col)
        d.rectangle([x1, y1 + 70, x2, y1 + 98], fill=hdr_col)
        d.text((x1 + 24, y1 + 14), title, fill=(255, 255, 255), font=f_hdr)
        d.text((x1 + 24, y1 + 58), author, fill=(215, 238, 226), font=f_sub)
        cy = y1 + 122
        for b in bullets:
            d.text((x1 + 24, cy), b, fill=(22, 38, 33), font=f_body)
            cy += 52

    def arrow(p1, p2, label="", lbl_off=(0, -32)):
        d.line([p1, p2], fill=(22, 58, 48), width=6)
        # simple arrowhead
        import math
        ang = math.atan2(p2[1] - p1[1], p2[0] - p1[0])
        sz = 18
        a1 = (p2[0] - sz * math.cos(ang - 0.45), p2[1] - sz * math.sin(ang - 0.45))
        a2 = (p2[0] - sz * math.cos(ang + 0.45), p2[1] - sz * math.sin(ang + 0.45))
        d.polygon([p2, a1, a2], fill=(22, 58, 48))
        if label:
            mx = (p1[0] + p2[0]) // 2 + lbl_off[0]
            my = (p1[1] + p2[1]) // 2 + lbl_off[1]
            bbox = d.textbbox((0, 0), label, font=f_lbl)
            tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
            d.rounded_rectangle([mx - tw // 2 - 10, my - 4, mx + tw // 2 + 10, my + th + 6], radius=8, fill=(232, 243, 237), outline=(140, 178, 162), width=2)
            d.text((mx - tw // 2, my), label, fill=(13, 37, 31), font=f_lbl)

    arrow((405, 560), (405, 444), "L_sun, L_lamp, Dir", (0, -14))
    arrow((740, 265), (861, 265), "M,H,G,FSM", (0, -40))
    arrow((865, 700), (744, 700), "Lamp/Audio", (0, -40))
    arrow((865, 620), (744, 380), "Care Impulses", (-18, -32))
    arrow((740, 620), (861, 380), "Wind", (28, 12))
    arrow((1535, 290), (1656, 380), "Verts/LOD", (0, -42))
    arrow((1535, 710), (1656, 620), "UI Guard", (0, 14))

    im.save(out_path, "PNG", optimize=True)
    return out_path


def add_bg(slide, color: RGBColor):
    bg = slide.background
    fill = bg.fill
    fill.solid()
    fill.fore_color.rgb = color


def add_rect(slide, x, y, w, h, fill_rgb: RGBColor, line_rgb: RGBColor | None = None, line_pt: float = 1.0, rounded: bool = False):
    shape_type = MSO_SHAPE.ROUNDED_RECTANGLE if rounded else MSO_SHAPE.RECTANGLE
    sh = slide.shapes.add_shape(shape_type, Inches(x), Inches(y), Inches(w), Inches(h))
    sh.fill.solid()
    sh.fill.fore_color.rgb = fill_rgb
    if line_rgb is not None:
        sh.line.color.rgb = line_rgb
        sh.line.width = Pt(line_pt)
    else:
        sh.line.fill.background()
    if rounded:
        sh.adjustments[0] = 0.06
    return sh


def add_text(slide, x, y, w, h, text: str, size: int = 16, bold: bool = False, italic: bool = False,
             color: RGBColor = C_INK, align=PP_ALIGN.LEFT, valign=MSO_ANCHOR.TOP, font_name: str = "Segoe UI"):
    tb = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = tb.text_frame
    tf.word_wrap = True
    tf.vertical_anchor = valign
    tf.margin_left = Inches(0.06)
    tf.margin_right = Inches(0.06)
    tf.margin_top = Inches(0.04)
    tf.margin_bottom = Inches(0.04)
    p = tf.paragraphs[0]
    p.alignment = align
    run = p.add_run()
    run.text = text
    run.font.name = font_name
    run.font.size = Pt(size)
    run.font.bold = bold
    run.font.italic = italic
    run.font.color.rgb = color
    return tb


def add_bullets(slide, x, y, w, h, items: list[tuple[str, str]], size: int = 14, color: RGBColor = C_INK,
                lead_color: RGBColor = C_FOREST, space_after: int = 5):
    tb = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = tb.text_frame
    tf.word_wrap = True
    tf.margin_left = Inches(0.06)
    tf.margin_right = Inches(0.06)
    tf.margin_top = Inches(0.04)
    tf.margin_bottom = Inches(0.04)
    for idx, (lead, body) in enumerate(items):
        p = tf.paragraphs[0] if idx == 0 else tf.add_paragraph()
        p.space_after = Pt(space_after)
        p.line_spacing = 1.12
        r0 = p.add_run()
        r0.text = "▸ "
        r0.font.name = "Segoe UI"
        r0.font.size = Pt(size)
        r0.font.bold = True
        r0.font.color.rgb = C_EMERALD_DARK
        if lead:
            r1 = p.add_run()
            r1.text = lead + " "
            r1.font.name = "Segoe UI"
            r1.font.size = Pt(size)
            r1.font.bold = True
            r1.font.color.rgb = lead_color
        r2 = p.add_run()
        r2.text = body
        r2.font.name = "Segoe UI"
        r2.font.size = Pt(size)
        r2.font.color.rgb = color
    return tb


def add_picture_fit(slide, img_path: Path, x, y, max_w, max_h, border: bool = True):
    with Image.open(img_path) as im:
        iw, ih = im.size
    scale = min(max_w / iw, max_h / ih)
    w = iw * scale
    h = ih * scale
    cx = x + (max_w - w) / 2.0
    cy = y + (max_h - h) / 2.0
    if border:
        add_rect(slide, cx - 0.03, cy - 0.03, w + 0.06, h + 0.06, C_WHITE, line_rgb=C_BORDER, line_pt=1.2)
    slide.shapes.add_picture(str(img_path), Inches(cx), Inches(cy), width=Inches(w), height=Inches(h))
    return cx, cy, w, h


def add_header(slide, title: str, tag: str, slide_num: int, total: int = 12):
    add_bg(slide, C_CREAM)
    add_rect(slide, 0, 0, 13.333, 0.96, C_FOREST)
    add_rect(slide, 0, 0.96, 13.333, 0.06, C_EMERALD)
    # Tag pill
    add_rect(slide, 0.45, 0.22, 1.85, 0.48, C_EMERALD_DARK, rounded=True)
    add_text(slide, 0.45, 0.22, 1.85, 0.48, tag, size=14, bold=True, color=C_WHITE, align=PP_ALIGN.CENTER, valign=MSO_ANCHOR.MIDDLE)
    add_text(slide, 2.45, 0.16, 10.45, 0.62, title, size=23, bold=True, color=C_IVORY, valign=MSO_ANCHOR.MIDDLE)
    # Footer
    add_rect(slide, 0, 7.12, 13.333, 0.38, RGBColor(0xEB, 0xF0, 0xEC))
    add_text(slide, 0.45, 7.14, 9.5, 0.32, "AASTMT ECE5702 — Multimedia & Virtual Reality  |  Topic 02: Virtual Plant Caretaker (Unity 6.7 LTS, URP 17.7 Forward+)", size=12, color=C_MUTED, valign=MSO_ANCHOR.MIDDLE)
    add_text(slide, 11.4, 7.14, 1.5, 0.32, f"Slide {slide_num} / {total}", size=12, bold=True, color=C_FOREST, align=PP_ALIGN.RIGHT, valign=MSO_ANCHOR.MIDDLE)


def add_kpi_strip(slide, y, items: list[tuple[str, str, RGBColor]]):
    n = len(items)
    gap = 0.22
    total_w = 12.433
    card_w = (total_w - gap * (n - 1)) / n
    for i, (val, lbl, accent) in enumerate(items):
        x = 0.45 + i * (card_w + gap)
        add_rect(slide, x, y, card_w, 1.02, C_WHITE, line_rgb=C_BORDER, line_pt=1.0, rounded=True)
        add_rect(slide, x, y, 0.10, 1.02, accent)
        add_text(slide, x + 0.18, y + 0.08, card_w - 0.24, 0.44, val, size=21, bold=True, color=accent)
        add_text(slide, x + 0.18, y + 0.54, card_w - 0.24, 0.42, lbl, size=12, color=C_MUTED)


def build_presentation() -> Path:
    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)
    blank = prs.slide_layouts[6]

    arch_png = QA_DIR / "architecture_diagram.png"
    build_architecture_diagram(arch_png)

    # =========================================================================
    # SLIDE 1 — TITLE SLIDE
    # =========================================================================
    s1 = prs.slides.add_slide(blank)
    add_bg(s1, C_FOREST)
    add_rect(s1, 0, 0, 13.333, 0.14, C_EMERALD)
    add_rect(s1, 0.55, 0.50, 5.15, 0.42, C_EMERALD_DARK, rounded=True)
    add_text(s1, 0.55, 0.50, 5.15, 0.42, "AASTMT ECE5702  •  TOPIC 02  •  UNITY 6.7 LTS", size=13, bold=True, color=C_IVORY, align=PP_ALIGN.CENTER, valign=MSO_ANCHOR.MIDDLE)
    add_text(s1, 0.55, 1.15, 6.2, 1.45, "Virtual Plant\nCaretaker", size=50, bold=True, color=C_IVORY)
    add_text(s1, 0.55, 2.72, 6.2, 0.95, "Real-Time 100% Procedural 3D Functional–Structural Botanical Simulation in URP 17.7 Forward+", size=20, color=C_SAGE)

    add_rect(s1, 0.55, 3.85, 6.0, 2.55, C_FOREST_CARD, line_rgb=C_EMERALD_DARK, line_pt=1.2, rounded=True)
    add_text(s1, 0.75, 3.98, 5.6, 0.38, "FIVE-MEMBER ENGINEERING TEAM", size=14, bold=True, color=C_EMERALD)
    add_text(s1, 0.75, 4.38, 5.6, 1.95,
             "• Member 1 — Roaa Ahmed Omran (221005006)\n"
             "• Member 2 — Ahmed Khalid (231005397)\n"
             "• Member 3 — Omar Abdel Nasser (221006892)\n"
             "• Member 4 — Hazem Taha (221006723)\n"
             "• Member 5 — Bassel Adel (221004095)",
             size=16, color=C_IVORY)

    add_picture_fit(s1, SHOTS_DIR / "06_Blooming_3Species_Greenhouse_1080p.png", 6.85, 0.95, 5.95, 4.8, border=False)
    add_rect(s1, 6.85, 5.88, 5.95, 0.52, C_FOREST_CARD, rounded=True)
    add_text(s1, 6.90, 5.92, 5.85, 0.44, "Zero External Plant Models  •  1920×1080 4× MSAA  •  >246 FPS @ 9p", size=13, bold=True, color=C_EMERALD, align=PP_ALIGN.CENTER, valign=MSO_ANCHOR.MIDDLE)
    add_text(s1, 0.55, 6.72, 12.2, 0.42, "Arab Academy for Science, Technology & Maritime Transport (AASTMT)  |  Multimedia & Virtual Reality", size=14, italic=True, color=C_SAGE)

    # =========================================================================
    # SLIDE 2 — PROBLEM, OBJECTIVES & SCOPE
    # =========================================================================
    s2 = prs.slides.add_slide(blank)
    add_header(s2, "Problem Statement, Objectives & Academic Scope", "MOTIVATION", 2)

    add_rect(s2, 0.45, 1.25, 6.0, 4.5, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s2, 0.65, 1.38, 5.6, 0.42, "Why Static Asset-Only Demos Fall Short", size=20, bold=True, color=C_TERRACOTTA)
    add_bullets(s2, 0.65, 1.88, 5.6, 3.7, [
        ("No Coupled Biology:", "Fixed timers cannot model evapotranspiration, root-rot toxicity, nutrient leaching, or light scorch."),
        ("Static Imported Meshes:", "Swapping pre-made 3D assets hides continuous phototropic bending, wilting droop, and bloom unfolding."),
        ("Unverified Claims:", "Most demos lack a controlled Baseline comparator, numerical error analysis, or real GPU scaling metrics."),
    ], size=15, space_after=8)

    add_rect(s2, 6.85, 1.25, 6.03, 4.5, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s2, 7.05, 1.38, 5.6, 0.42, "Topic 02 Core Engineering Objectives", size=20, bold=True, color=C_EMERALD_DARK)
    add_bullets(s2, 7.05, 1.88, 5.6, 3.7, [
        ("Coupled ODE/RK4 Physiology:", "5-variable state [M, L, N, H, G] across 3 species & 6-state hysteresis FSM."),
        ("100% Procedural 3D & Shaders:", "Zero downloaded plant models—custom C# FSPM meshes + 4-pass URP 17.7 Forward+ shader."),
        ("Interactive Greenhouse:", "3D raycast care, 24h lighting/weather, PBR soil wetness, spatial audio & Split-View ablation."),
        ("Strict Verification:", "30/30 scientific suite, 18-run DX11 scaling & 12 reproducible IEEE figures."),
    ], size=15, space_after=7)

    add_rect(s2, 0.45, 5.95, 12.433, 0.92, RGBColor(0xFD, 0xF4, 0xE6), line_rgb=C_AMBER, line_pt=1.5, rounded=True)
    add_text(s2, 0.68, 6.08, 12.0, 0.68,
             "Academic Scope Disclaimer (Topic 02 Compliance): Built strictly for interactive multimedia graphics, virtual reality, and simulation engineering evaluation. Zero clinical, medical, or therapeutic stress-reduction claims are made.",
             size=16, bold=True, color=RGBColor(0x6E, 0x45, 0x09), valign=MSO_ANCHOR.MIDDLE)

    # =========================================================================
    # SLIDE 3 — SYSTEM ARCHITECTURE & 5-MEMBER OWNERSHIP
    # =========================================================================
    s3 = prs.slides.add_slide(blank)
    add_header(s3, "Modular 5-Subsystem Architecture & Data Contracts", "ARCHITECTURE", 3)
    add_picture_fit(s3, arch_png, 0.45, 1.18, 12.433, 5.2, border=True)
    add_rect(s3, 0.45, 6.46, 12.433, 0.54, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s3, 0.65, 6.50, 12.0, 0.46,
             "Locked Integration Standards: Unity 6000.7.0f1  •  URP 17.7 Forward+ (_CLUSTER_LIGHT_LOOP)  •  MPB GetPropertyBlock Safety  •  2-Tier Automated CI/CD",
             size=15, bold=True, color=C_FOREST, align=PP_ALIGN.CENTER, valign=MSO_ANCHOR.MIDDLE)

    # =========================================================================
    # SLIDE 4 — MEMBER 1 (ROAA AHMED OMRAN)
    # =========================================================================
    s4 = prs.slides.add_slide(blank)
    add_header(s4, "Member 1: Coupled ODE/RK4 Physiology & Hysteresis FSM", "MEMBER 1", 4)
    add_text(s4, 0.45, 1.10, 12.4, 0.38, "Roaa Ahmed Omran (221005006)  —  Unity_Project/Assets/Scripts/Simulation/ & Assets/Config/", size=15, bold=True, color=C_EMERALD_DARK)

    add_rect(s4, 0.45, 1.54, 6.1, 4.20, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s4, 0.65, 1.64, 5.7, 0.38, "Implemented Coupled 5-Variable System", size=18, bold=True, color=C_FOREST)
    add_bullets(s4, 0.65, 2.06, 5.7, 3.58, [
        ("State Vector:", "x(t) = [M, L, N, H, G]^T (G_max = 1.25) with linear band suitabilities S_z (margin 0.22)."),
        ("Sub-Stepped Solvers:", "4th-order RK4 (default) & Forward Euler capped at h_max = 0.05 s (1× / 10× / 60× stable)."),
        ("6-State Hysteresis FSM:", "Dormant (H ≤ 0.16, exit > 0.19), Wilting (H ≤ 0.42, exit > 0.53), Veg (≥ 0.22), Bud (≥ 0.55/0.50), Bloom (≥ 0.85/0.75)."),
        ("Atomic JSON Save/Load:", "Temp-file swap + unique entry tracking persists all 3 plants, FSM logs, solver & clock."),
    ], size=14, space_after=6)

    # 3-Species Table on Right
    add_rect(s4, 6.78, 1.54, 6.1, 4.15, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s4, 6.98, 1.66, 5.7, 0.40, "Exact Species Profiles (Assets/Config/*.asset)", size=19, bold=True, color=C_FOREST)
    tbl_shape = s4.shapes.add_table(4, 5, Inches(6.95), Inches(2.18), Inches(5.75), Inches(2.45))
    tbl = tbl_shape.table
    headers = ["Species", "Opt. M", "Opt. L", "r_g", "Key Risk"]
    rows_m1 = [
        ["Sunburst Herb", "0.35–0.75", "0.35–0.95", "0.0105", "Drought <0.18"],
        ["Desert Succulent", "0.12–0.55", "0.55–1.00", "0.0060", "3.0× Root-Rot"],
        ["Shade Orchid", "0.50–0.85", "0.25–0.85", "0.0072", "Scorch >0.85"],
    ]
    col_w = [1.55, 0.98, 0.98, 0.78, 1.46]
    for ci, w in enumerate(col_w):
        tbl.columns[ci].width = Inches(w)
    for ci, h in enumerate(headers):
        cell = tbl.cell(0, ci)
        cell.fill.solid(); cell.fill.fore_color.rgb = C_FOREST
        p = cell.text_frame.paragraphs[0]; p.alignment = PP_ALIGN.CENTER
        r = p.add_run(); r.text = h; r.font.name = "Segoe UI"; r.font.size = Pt(13); r.font.bold = True; r.font.color.rgb = C_WHITE
    for ri, row in enumerate(rows_m1, start=1):
        for ci, val in enumerate(row):
            cell = tbl.cell(ri, ci)
            cell.fill.solid(); cell.fill.fore_color.rgb = C_WHITE if ri % 2 else C_CREAM
            p = cell.text_frame.paragraphs[0]; p.alignment = PP_ALIGN.LEFT if ci == 0 else PP_ALIGN.CENTER
            r = p.add_run(); r.text = val; r.font.name = "Segoe UI"; r.font.size = Pt(13); r.font.color.rgb = C_INK
    add_text(s4, 6.95, 4.78, 5.75, 0.80,
             "Care Impulses: Water (+0.26 M Herb/Orchid, +0.20 Succulent), Fertilize (+0.28 N, burn >0.95), Prune (+0.12 H, −0.08 M relief).",
             size=14, italic=True, color=C_MUTED)

    add_kpi_strip(s4, 5.92, [
        ("8 / 8 PASS", "SelfTest.RunBatch verified", C_EMERALD_DARK),
        ("h_max = 0.05 s", "1× / 10× / 60× sub-stepped", C_FOREST),
        ("±0.03 Hyst.", "Zero FSM boundary chatter", C_TERRACOTTA),
        ("Atomic JSON", "Multi-plant Save/Load", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 5 — MEMBER 2 (AHMED KHALID)
    # =========================================================================
    s5 = prs.slides.add_slide(blank)
    add_header(s5, "Member 2: Procedural FSPM Geometry, LOD & URP Forward+ Shader", "MEMBER 2", 5)
    add_text(s5, 0.45, 1.10, 12.4, 0.38, "Ahmed Khalid (231005397)  —  Unity_Project/Assets/Scripts/Geometry/ & Assets/Shaders/", size=15, bold=True, color=C_EMERALD_DARK)

    add_rect(s5, 0.45, 1.54, 6.25, 4.22, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_bullets(s5, 0.62, 1.64, 5.92, 4.02, [
        ("Zero Imported Plant Models:", "100% C# UnityEngine.Mesh synthesis across 3 submeshes (Stem, Leaves, Petals)."),
        ("Three Distinct Silhouettes:", "Herb (137.508° golden-angle crown), Succulent (3D wedge rosette + spire), Orchid (bilateral blossoms)."),
        ("Quaternion Tubes & Phototropism:", "Twist-free parallel-transport frames bend toward DominantLightDir with rim-safe droop."),
        ("3-Tier Distance LOD:", "LOD0→LOD2 reduces Blooming triangles by 64.5%–85.8% at 0.000000 normal error."),
        ("URP 17.7 Forward+ Shader:", "4-pass FoliageWindURP (Cull Back, _CLUSTER_LIGHT_LOOP, wind sway & translucency)."),
    ], size=14, space_after=6)

    add_picture_fit(s5, SHOTS_DIR / "07_CloseUp_Shade_Orchid_1080p.png", 6.95, 1.54, 5.93, 4.22, border=True)

    add_kpi_strip(s5, 5.92, [
        ("54 / 54 PASS", "3 species × 6 states × 3 LODs", C_EMERALD_DARK),
        ("0.96–2.10 ms", "Warm LOD0 rebuild latency", C_FOREST),
        ("64.5%–85.8%", "LOD0→LOD2 tri reduction", C_TERRACOTTA),
        ("0.000000", "Max normal error (all 54)", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 6 — MEMBER 3 (OMAR ABDEL NASSER)
    # =========================================================================
    s6 = prs.slides.add_slide(blank)
    add_header(s6, "Member 3: 3D Raycast Care Tools, Particle VFX & Orbit Camera", "MEMBER 3", 6)
    add_text(s6, 0.45, 1.10, 12.4, 0.38, "Omar Abdel Nasser (221006892)  —  Unity_Project/Assets/Scripts/Interaction/ & Prefabs/Interaction/", size=15, bold=True, color=C_EMERALD_DARK)

    add_rect(s6, 0.45, 1.54, 6.25, 4.22, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_bullets(s6, 0.62, 1.64, 5.92, 4.02, [
        ("3D Inverse-Projection Raycasting:", "New Input System clicks select any pot/plant/soil or toggle the Grow Lamp directly."),
        ("Biological & UI Guards:", "Rejects Seedling pruning (InvalidStage), enforces cooldowns, and blocks HUD pass-through."),
        ("Procedural URP Burst VFX:", "Synthesizes water droplets, golden fertilizer sparkles, leaf prunes & diegetic glow rings."),
        ("Damped Orbit & Focus Camera:", "Exponentially smoothed Overview (all 3 pots) & Close-Up orbit modes."),
        ("Telemetry API:", "SimulateInteraction(...) drives deterministic M5 raycast accuracy & latency audits."),
    ], size=14, space_after=6)

    add_picture_fit(s6, SHOTS_DIR / "08_Water_VFX_Soil_Wetness_1080p.png", 6.95, 1.54, 5.93, 4.22, border=True)

    add_kpi_strip(s6, 5.92, [
        ("14 / 14 (100%)", "Raycast & rejection accuracy", C_EMERALD_DARK),
        ("0.0808 ms", "Mean interaction latency", C_FOREST),
        ("6 / 6 Prefabs", "PrefabBuilder validated", C_TERRACOTTA),
        ("0 Bleed-Through", "PointerOverUI guard verified", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 7 — MEMBER 4 (HAZEM TAHA)
    # =========================================================================
    s7 = prs.slides.add_slide(blank)
    add_header(s7, "Member 4: Day/Night URP Lighting, PBR Soil & Spatial 3D Audio", "MEMBER 4", 7)
    add_text(s7, 0.45, 1.10, 12.4, 0.38, "Hazem Taha (221006723)  —  Unity_Project/Assets/Scripts/Environment/ & Prefabs/Environment/", size=15, bold=True, color=C_EMERALD_DARK)

    add_rect(s7, 0.45, 1.54, 6.25, 4.22, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_bullets(s7, 0.62, 1.64, 5.92, 4.02, [
        ("24h Solar/Lunar Arc & Weather:", "Sunny (1.00), PartlyCloudy (0.65), Overcast (0.35) drive irradiance, shadows & wind."),
        ("Forward+ Overhead Grow Lamp:", "Adds +0.58 photosynthetic light via emissive bulb & SpotLight on M2's clustered shader."),
        ("MPB-Safe PBR Soil Wetness:", "Darkens albedo and raises wet smoothness using GetPropertyBlock first."),
        ("Atmospheric Soft Dust Motes:", "Procedural circular-bokeh particles respond smoothly to sunlight and weather."),
        ("44.1 kHz Spatial 3D PCM Audio:", "Equal-power day ↔ night crossfade plus 3D care SFX & FSM state chimes."),
    ], size=14, space_after=6)

    add_picture_fit(s7, SHOTS_DIR / "09_Midnight_Overcast_GrowLamp_1080p.png", 6.95, 1.54, 5.93, 4.22, border=True)

    add_kpi_strip(s7, 5.92, [
        ("4 / 4 Prefabs", "0 missing scripts, 0 errors", C_EMERALD_DARK),
        ("+0.58 Light", "Forward+ Grow Lamp boost", C_TERRACOTTA),
        ("44.1 kHz PCM", "Procedural spatial audio", C_FOREST),
        ("MPB-Safe", "Preserves sibling MPBs", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 8 — MEMBER 5 (BASSEL ADEL)
    # =========================================================================
    s8 = prs.slides.add_slide(blank)
    add_header(s8, "Member 5: Split View, Responsive Full HD HUD & Benchmarks", "MEMBER 5", 8)
    add_text(s8, 0.45, 1.10, 12.4, 0.38, "Bassel Adel (221004095)  —  Unity_Project/Assets/Scripts/{Evaluation,UI,Editor}/ & Results/", size=15, bold=True, color=C_EMERALD_DARK)

    add_rect(s8, 0.45, 1.54, 6.25, 4.22, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_bullets(s8, 0.62, 1.64, 5.92, 4.02, [
        ("Controlled Baseline & Split View:", "Lecture-6 Camera.rect Left Proposed vs. Right Baseline with synced care & 20/20 teardown."),
        ("Full HD HUD & Main Menu:", "Crisp 1920×1080 Segoe UI dashboard, live M(t)/H(t) graph & instant same-frame Settings."),
        ("Isolated 30-Scenario Suite:", "Verifies 3 species × 10 protocols (6/6 SHA-256 schedules) without altering live plants."),
        ("Standalone DX11 Profiler:", "1/3/9-plant graphical FPS, 1% low, P95 frame time & 5,000 ms GPU outlier guard."),
        ("One-Command IEEE Plots:", "Python pipeline reproduces all 12 300-DPI PNG + Vector PDF publication figures."),
    ], size=14, space_after=6)

    add_picture_fit(s8, SHOTS_DIR / "11_Split_View_Proposed_vs_Baseline_1080p.png", 6.95, 1.54, 5.93, 4.22, border=True)

    add_kpi_strip(s8, 5.92, [
        ("30 / 30 PASS", "Scientific 10 × 3 species", C_EMERALD_DARK),
        ("20 / 20 Cycles", "Zero AudioListener leaks", C_FOREST),
        ("12 / 12 Figures", "300-DPI PNG + Vector PDF", C_TERRACOTTA),
        ("0.9–2.1 ms", "Same-frame Settings toggle", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 9 — RESULTS: BIOLOGICAL ABLATION & NUMERICAL ACCURACY
    # =========================================================================
    s9 = prs.slides.add_slide(blank)
    add_header(s9, "Results: Proposed vs. Baseline Ablation & Euler vs. RK4", "RESULTS 1/2", 9)

    add_picture_fit(s9, PLOTS_DIR / "fig02_proposed_vs_baseline_ablation.png", 0.45, 1.20, 6.08, 4.25, border=True)
    add_picture_fit(s9, PLOTS_DIR / "fig10_euler_vs_rk4_sse.png", 6.80, 1.20, 6.08, 4.25, border=True)

    add_rect(s9, 0.45, 5.60, 12.433, 1.35, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_bullets(s9, 0.65, 5.68, 12.0, 1.20, [
        ("Biological Fidelity (Left):", "Under 22 matched overwatering actions, Proposed ODE collapses cleanly to Dormant (H=0.000, G=0.161–0.185) across all 3 species, whereas Baseline falsely blooms (H=1.000, G=0.888–0.941)."),
        ("Numerical Fidelity (Right):", "Across 12 runs at 60× acceleration, 4th-order RK4 cuts aggregate SSE by 805×–101,739× vs. Forward Euler (9.49e-11–7.99e-10 SSE at h_max=0.05 s) with 100% exact FSM match."),
    ], size=15, space_after=6)

    # =========================================================================
    # SLIDE 10 — RESULTS: REAL-TIME DX11 SCALING & RAYCAST BENCHMARKS
    # =========================================================================
    s10 = prs.slides.add_slide(blank)
    add_header(s10, "Results: Real DX11 Scaling (147,488 Frames) & Raycast Audit", "RESULTS 2/2", 10)

    add_picture_fit(s10, PLOTS_DIR / "fig12_standalone_lod_scaling.png", 0.45, 1.20, 6.08, 4.25, border=True)
    add_picture_fit(s10, PLOTS_DIR / "fig11_m3_interaction_accuracy_latency.png", 6.80, 1.20, 6.08, 4.25, border=True)

    add_kpi_strip(s10, 5.82, [
        ("253.76 FPS", "9p Auto-LOD (P95 = 5.24 ms)", C_EMERALD_DARK),
        ("246.23 FPS", "9p LOD0 (>4× 60 FPS target)", C_FOREST),
        ("147,488 Frames", "18 standalone DX11 runs", C_TERRACOTTA),
        ("100% / 0.081 ms", "14/14 Raycast mean latency", C_EMERALD_DARK),
    ])

    # =========================================================================
    # SLIDE 11 — LIMITATIONS, CI/CD DISCIPLINE & AI DISCLOSURE
    # =========================================================================
    s11 = prs.slides.add_slide(blank)
    add_header(s11, "Honest Limitations, 2-Tier CI/CD & Section 08 Disclosure", "GOVERNANCE", 11)

    add_rect(s11, 0.45, 1.25, 6.05, 5.65, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s11, 0.65, 1.40, 5.65, 0.42, "Honest Engineering Limitations", size=20, bold=True, color=C_TERRACOTTA)
    add_bullets(s11, 0.65, 1.92, 5.65, 4.8, [
        ("Lumped 0-D Soil Model:", "Soil wetness and root-rot are modeled per-pot rather than 3-D finite-element Richards transport."),
        ("Procedural Surface Detail:", "Leaves rely on vertex colors & custom HLSL lighting rather than scanned micro-venation maps."),
        ("DX11 Driver GPU Timers:", "Hardware gpuFrameTime varies across integrated drivers; primary benchmarks use focused wall-clock DX11 frame timings with a 5,000 ms outlier guard."),
        ("Future Work:", "HMD stereo VR deployment, spatial hand tracking, and formal usability evaluation."),
    ], size=16, space_after=10)

    add_rect(s11, 6.80, 1.25, 6.08, 2.75, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s11, 7.00, 1.38, 5.65, 0.40, "2-Tier Automated CI/CD & Release", size=18, bold=True, color=C_EMERALD_DARK)
    add_bullets(s11, 7.00, 1.84, 5.65, 2.05, [
        ("Tier-1 GitHub Actions:", "Checks A–H (artifacts, .meta, Unity 6000.7/Forward+, MPB, Section 08, data/plots)."),
        ("Tier-2 Local Unity CI & CD:", "0 errors, 0 warnings, 0 shader errors; verified Full HD 1920×1080 Windows x64 .exe + SHA-256."),
    ], size=14, space_after=6)

    add_rect(s11, 6.80, 4.18, 6.08, 2.72, C_WHITE, line_rgb=C_BORDER, rounded=True)
    add_text(s11, 7.00, 4.30, 5.65, 0.40, "Procedural Provenance & AI Disclosure", size=18, bold=True, color=C_FOREST)
    add_text(s11, 7.00, 4.76, 5.68, 2.05,
             "• 100% Procedural Assets: Zero downloaded 3D plant models, textures, or audio clips.\n\n"
             "• Transparent AI Disclosure (Sec. 08): AI coding assistants (Google Antigravity, Claude, ChatGPT) supported scaffolding, Unity 6.7/URP 17.7 API checks, CI scripts, and editing. All equations, shaders, and benchmarks were independently verified in Unity 6000.7.0f1 by all 5 authors.",
             size=13, color=C_INK)

    # =========================================================================
    # SLIDE 12 — LIVE DEMO & Q&A
    # =========================================================================
    s12 = prs.slides.add_slide(blank)
    add_bg(s12, C_FOREST)
    add_rect(s12, 0, 0, 13.333, 0.14, C_EMERALD)
    add_text(s12, 0.55, 0.42, 12.2, 0.72, "Live Demonstration & Q&A", size=40, bold=True, color=C_IVORY, align=PP_ALIGN.CENTER)
    add_text(s12, 0.55, 1.12, 12.2, 0.44, "Full HD 1920×1080  •  4× MSAA  •  Standalone Windows x64 Release (v1.0.1)", size=18, color=C_SAGE, align=PP_ALIGN.CENTER)

    add_picture_fit(s12, SHOTS_DIR / "01_Main_Menu_1080p.png", 0.55, 1.72, 5.95, 3.55, border=False)
    add_picture_fit(s12, SHOTS_DIR / "06_Blooming_3Species_Greenhouse_1080p.png", 6.83, 1.72, 5.95, 3.55, border=False)

    add_rect(s12, 0.55, 5.48, 12.23, 1.48, C_FOREST_CARD, line_rgb=C_EMERALD_DARK, line_pt=1.2, rounded=True)
    add_text(s12, 0.80, 5.60, 11.7, 0.36, "LIVE DEMO HIGHLIGHTS (Demo.mp4 — 1080p WITH BURNED-IN SUBTITLES)", size=15, bold=True, color=C_EMERALD)
    add_text(s12, 0.80, 6.00, 11.7, 0.88,
             "1) Main Menu & How to Play   →   2) 3 Procedural Species & Close-Up Orbit   →   3) Water/Fertilize/Seedling Prune Guard\n"
             "4) Weather, Night & Forward+ Grow Lamp   →   5) 60× RK4 Growth & Stress Contrast   →   6) Split-View Proposed vs. Baseline & Save/Load",
             size=15, color=C_IVORY)

    out_pptx = REPO_ROOT / "Presentation.pptx"
    prs.save(str(out_pptx))
    print(f"Generated {out_pptx} | slides={len(prs.slides)} | size={out_pptx.stat().st_size / (1024*1024):.2f} MB")

    # Programmatic geometry bounds & overlap audit across all 12 slides
    issues = 0
    for si, sl in enumerate(prs.slides, start=1):
        for sh in sl.shapes:
            l = sh.left / 914400.0
            t = sh.top / 914400.0
            r = (sh.left + sh.width) / 914400.0
            b = (sh.top + sh.height) / 914400.0
            if l < -0.05 or t < -0.05 or r > 13.40 or b > 7.56:
                print(f"  WARN Slide {si} shape '{sh.name}' out of bounds: ({l:.2f},{t:.2f},{r:.2f},{b:.2f})")
                issues += 1
    print(f"Slide bounds check: {len(prs.slides)} slides checked, {issues} out-of-bounds issues.")
    return out_pptx


if __name__ == "__main__":
    build_presentation()
