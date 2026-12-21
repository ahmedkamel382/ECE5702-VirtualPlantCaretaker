#!/usr/bin/env python3
"""
AASTMT ECE5702 — Virtual Plant Caretaker (Topic 02)
Generates publication-grade 4-page IEEE two-column conference paper (Paper/Paper.pdf)
plus renders every page to Unity_Project/Logs/PaperQA/page_X.png for visual inspection.
"""
from __future__ import annotations

import os
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

from reportlab.lib.pagesizes import letter
from reportlab.lib.units import inch
from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER, TA_JUSTIFY, TA_LEFT
from reportlab.lib.styles import ParagraphStyle
from reportlab.platypus import (
    BaseDocTemplate,
    Frame,
    FrameBreak,
    Image as RLImage,
    NextPageTemplate,
    PageTemplate,
    Paragraph,
    Spacer,
    Table,
    TableStyle,
    KeepTogether,
)

REPO_ROOT = Path(__file__).resolve().parent.parent
PAPER_DIR = REPO_ROOT / "Paper"
PLOTS_DIR = REPO_ROOT / "Results" / "plots"
SHOTS_DIR = REPO_ROOT / "Results" / "screenshots"
QA_DIR = REPO_ROOT / "Unity_Project" / "Logs" / "PaperQA"
QA_DIR.mkdir(parents=True, exist_ok=True)


def render_math_block(lines: list[str], out_path: Path, fontsize: float = 9.8, dpi: int = 350) -> tuple[float, float]:
    """Render clean LaTeX math equations via matplotlib mathtext to tight crisp PNG."""
    plt.rcParams["mathtext.fontset"] = "stix"
    plt.rcParams["font.family"] = "STIXGeneral"
    fig_h = 0.27 * len(lines) + 0.08
    fig = plt.figure(figsize=(3.55, fig_h), dpi=dpi)
    fig.patch.set_facecolor("white")
    y_positions = [1.0 - (i + 0.52) / len(lines) for i in range(len(lines))]
    for y, line in zip(y_positions, lines):
        fig.text(0.01, y, line, fontsize=fontsize, va="center", ha="left", color="black")
    fig.savefig(out_path, dpi=dpi, bbox_inches="tight", pad_inches=0.03, facecolor="white")
    plt.close(fig)
    with Image.open(out_path) as im:
        return im.width / dpi, im.height / dpi


def make_visual_composite(out_path: Path) -> Path:
    """Create crisp single-column 3-panel 300-DPI composite: (a) 3-Species Blooming on top, (b) Midnight Grow Lamp & (c) Split View below."""
    paths = [
        SHOTS_DIR / "03_Blooming_3Species_Greenhouse_1080p.png",
        SHOTS_DIR / "05_Midnight_Overcast_GrowLamp_1080p.png",
        SHOTS_DIR / "06_Split_View_Proposed_vs_Baseline_1080p.png",
    ]
    top_w, top_h = 1080, 560
    bot_w, bot_h = 532, 300
    gap = 16
    lbl_h = 34
    total_w = top_w
    total_h = top_h + lbl_h + gap + bot_h + lbl_h
    canvas = Image.new("RGB", (total_w, total_h), (255, 255, 255))
    draw = ImageDraw.Draw(canvas)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/timesbd.ttf", 24)
    except Exception:
        font = ImageFont.load_default()

    # Top: (a) Blooming 3-Species (slight center crop to 1080x560 preserving HUD & pots)
    im0 = Image.open(paths[0]).convert("RGB").resize((top_w, top_h), Image.Resampling.LANCZOS)
    canvas.paste(im0, (0, 0))
    draw.rectangle([0, 0, top_w - 1, top_h - 1], outline=(40, 40, 40), width=2)
    lbl0 = "(a) Three 100% Procedural Blooming Species & Responsive HUD"
    tw0 = draw.textbbox((0, 0), lbl0, font=font)[2]
    draw.text(((top_w - tw0) // 2, top_h + 4), lbl0, fill=(0, 0, 0), font=font)

    # Bottom row: (b) Midnight Grow Lamp + (c) Split View
    y_bot = top_h + lbl_h + gap
    for idx, (p, lbl) in enumerate([(paths[1], "(b) Midnight Forward+ Grow Lamp"), (paths[2], "(c) Lecture-6 Split View")]):
        im = Image.open(p).convert("RGB").resize((bot_w, bot_h), Image.Resampling.LANCZOS)
        x = idx * (bot_w + gap)
        canvas.paste(im, (x, y_bot))
        draw.rectangle([x, y_bot, x + bot_w - 1, y_bot + bot_h - 1], outline=(40, 40, 40), width=2)
        tw = draw.textbbox((0, 0), lbl, font=font)[2]
        draw.text((x + (bot_w - tw) // 2, y_bot + bot_h + 4), lbl, fill=(0, 0, 0), font=font)

    canvas.save(out_path, "PNG", optimize=True)
    return out_path


def make_rl_image(img_path: Path, target_w_in: float, max_h_in: float | None = None) -> RLImage:
    with Image.open(img_path) as im:
        aspect = im.height / im.width
    w = target_w_in * inch
    h = w * aspect
    if max_h_in is not None and h > max_h_in * inch:
        h = max_h_in * inch
        w = h / aspect
    return RLImage(str(img_path), width=w, height=h)


def build_paper() -> Path:
    pdf_path = PAPER_DIR / "Paper.pdf"
    comp_path = QA_DIR / "fig1_composite.png"
    eq1_path = QA_DIR / "eq_ode_block.png"
    make_visual_composite(comp_path)

    render_math_block(
        [
            r"$\dot{L} = k_{\mathrm{adapt}}(L_{\mathrm{target}} - L),\quad \dot{M} = -k_{\mathrm{evap}}(0.55 + 0.90L)(0.70 + 0.65g)$   (1)",
            r"$\dot{N} = -k_{\mathrm{cons}}(0.35 + 0.95S_M S_L H)(0.60 + 0.60g) - k_{\mathrm{leach}}\max(0, M - M_{\mathrm{over}})$ (2)",
            r"$\dot{H} = r(\sigma)\,k_{\mathrm{heal}}\bar{S}(1.15 - H) - k_{\mathrm{decay}}\sigma,\quad r(\sigma)=\mathbb{I}(\sigma < 0.10)$   (3)",
            r"$\dot{G} = k_{\mathrm{grow}}\sqrt{\min(S_M,S_L,S_N)\cdot S_M S_L S_N}\,H\,(0.25 + 0.75(1-g))$   (4)",
        ],
        eq1_path,
        fontsize=8.3,
        dpi=350,
    )

    page_w, page_h = letter  # 8.5 x 11 in
    margin_x = 0.60 * inch
    margin_top = 0.62 * inch
    margin_bot = 0.60 * inch
    gutter = 0.22 * inch
    full_w = page_w - 2 * margin_x
    col_w = (full_w - gutter) / 2.0

    # Page 1: top header frame (title + authors + spanning Fig. 1 optional? Keep title+authors in top frame, 2 cols below)
    title_h = 1.68 * inch
    col_h_p1 = page_h - margin_top - margin_bot - title_h - 0.06 * inch
    col_h_full = page_h - margin_top - margin_bot

    # Page 2+: 2 full columns; Page 3 has top spanning frame for Fig. 1 composite (clean IEEE figure*)
    fig_top_h = 1.72 * inch
    col_h_figtop = page_h - margin_top - margin_bot - fig_top_h - 0.08 * inch

    def draw_page_chrome(canvas, doc):
        canvas.saveState()
        canvas.setFont("Times-Roman", 8)
        canvas.setFillColor(colors.HexColor("#444444"))
        if doc.page > 1:
            canvas.drawString(margin_x, page_h - 0.42 * inch, "AASTMT ECE5702 — Multimedia & Virtual Reality (Topic 02: Virtual Plant Caretaker)")
            canvas.drawRightString(page_w - margin_x, page_h - 0.42 * inch, f"Page {doc.page}")
        else:
            canvas.drawCentredString(page_w / 2.0, 0.36 * inch, "Arab Academy for Science, Technology & Maritime Transport (AASTMT) — ECE5702 Final Project Paper")
        canvas.restoreState()

    doc = BaseDocTemplate(
        str(pdf_path),
        pagesize=letter,
        leftMargin=margin_x,
        rightMargin=margin_x,
        topMargin=margin_top,
        bottomMargin=margin_bot,
        title="Virtual Plant Caretaker: Real-Time Procedural FSPM Botanical Simulation in Unity 6.7 LTS",
        author="Roaa Ahmed Omran, Ahmed Khalid, Omar Abdel Nasser, Hazem Taha, Bassel Adel",
    )

    p1_frames = [
        Frame(margin_x, page_h - margin_top - title_h, full_w, title_h, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="p1_title"),
        Frame(margin_x, margin_bot, col_w, col_h_p1, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="p1_left"),
        Frame(margin_x + col_w + gutter, margin_bot, col_w, col_h_p1, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="p1_right"),
    ]
    two_col_frames = [
        Frame(margin_x, margin_bot, col_w, col_h_full, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="left"),
        Frame(margin_x + col_w + gutter, margin_bot, col_w, col_h_full, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="right"),
    ]
    fig_top_frames = [
        Frame(margin_x, page_h - margin_top - fig_top_h, full_w, fig_top_h, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="top_span"),
        Frame(margin_x, margin_bot, col_w, col_h_figtop, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="ft_left"),
        Frame(margin_x + col_w + gutter, margin_bot, col_w, col_h_figtop, leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0, id="ft_right"),
    ]

    doc.addPageTemplates([
        PageTemplate(id="FirstPage", frames=p1_frames, onPage=draw_page_chrome),
        PageTemplate(id="FigTopPage", frames=fig_top_frames, onPage=draw_page_chrome),
        PageTemplate(id="TwoCol", frames=two_col_frames, onPage=draw_page_chrome),
    ])

    # Typography tuned cleanly so all 4 pages are balanced & filled cleanly
    s_title = ParagraphStyle("Title", fontName="Times-Bold", fontSize=16.5, leading=19.5, alignment=TA_CENTER, spaceAfter=5)
    s_author = ParagraphStyle("Author", fontName="Times-Roman", fontSize=9.2, leading=11.5, alignment=TA_CENTER, spaceAfter=2)
    s_affil = ParagraphStyle("Affil", fontName="Times-Italic", fontSize=8.6, leading=10.5, alignment=TA_CENTER, spaceAfter=4)
    s_abs = ParagraphStyle("Abs", fontName="Times-Roman", fontSize=8.8, leading=10.6, alignment=TA_JUSTIFY, spaceAfter=4)
    s_sec = ParagraphStyle("Sec", fontName="Times-Bold", fontSize=10.0, leading=12.0, alignment=TA_CENTER, spaceBefore=7.5, spaceAfter=3.5, keepWithNext=True)
    s_sub = ParagraphStyle("Sub", fontName="Times-Italic", fontSize=9.4, leading=11.2, alignment=TA_LEFT, spaceBefore=4.5, spaceAfter=2.5, keepWithNext=True)
    s_body = ParagraphStyle("Body", fontName="Times-Roman", fontSize=9.2, leading=11.0, alignment=TA_JUSTIFY, firstLineIndent=10, spaceAfter=3.0)
    s_body0 = ParagraphStyle("Body0", parent=s_body, firstLineIndent=0)
    s_cap = ParagraphStyle("Cap", fontName="Times-Roman", fontSize=8.0, leading=9.5, alignment=TA_LEFT, spaceBefore=2.5, spaceAfter=5)
    s_tcap = ParagraphStyle("TCap", fontName="Times-Bold", fontSize=8.0, leading=9.6, alignment=TA_CENTER, spaceBefore=5, spaceAfter=2.5)
    s_ref = ParagraphStyle("Ref", fontName="Times-Roman", fontSize=8.0, leading=9.6, alignment=TA_JUSTIFY, leftIndent=14, firstLineIndent=-14, spaceAfter=2.2)

    def make_ieee_table(data: list[list[str]], col_widths_in: list[float], font_size: float = 7.2) -> Table:
        t = Table(data, colWidths=[w * inch for w in col_widths_in])
        t.setStyle(TableStyle([
            ("FONTNAME", (0, 0), (-1, 0), "Times-Bold"),
            ("FONTNAME", (0, 1), (-1, -1), "Times-Roman"),
            ("FONTSIZE", (0, 0), (-1, -1), font_size),
            ("LEADING", (0, 0), (-1, -1), font_size + 1.6),
            ("ALIGN", (1, 0), (-1, -1), "CENTER"),
            ("ALIGN", (0, 0), (0, -1), "LEFT"),
            ("VALIGN", (0, 0), (-1, -1), "MIDDLE"),
            ("LINEABOVE", (0, 0), (-1, 0), 0.9, colors.black),
            ("LINEBELOW", (0, 0), (-1, 0), 0.6, colors.black),
            ("LINEBELOW", (0, -1), (-1, -1), 0.9, colors.black),
            ("TOPPADDING", (0, 0), (-1, -1), 2.0),
            ("BOTTOMPADDING", (0, 0), (-1, -1), 2.0),
            ("LEFTPADDING", (0, 0), (-1, -1), 2.5),
            ("RIGHTPADDING", (0, 0), (-1, -1), 2.5),
            ("ROWBACKGROUNDS", (0, 1), (-1, -1), [colors.white, colors.HexColor("#F5F7F5")]),
        ]))
        return t

    story = []

    # ---- PAGE 1 TOP SPANNING HEADER ----
    story.append(Paragraph(
        "Virtual Plant Caretaker: A Real-Time Procedural Functional–Structural Botanical Simulation in Unity 6.7 LTS",
        s_title,
    ))
    story.append(Paragraph(
        "<b>Roaa Ahmed Omran</b> (221005006), <b>Ahmed Khalid</b> (231005397), <b>Omar Abdel Nasser</b> (221006892), "
        "<b>Hazem Taha</b> (221006723), and <b>Bassel Adel</b> (221004095)",
        s_author,
    ))
    story.append(Paragraph(
        "Department of Electronics &amp; Communications Engineering (ECE5702 — Multimedia &amp; Virtual Reality)<br/>"
        "Arab Academy for Science, Technology &amp; Maritime Transport (AASTMT), Egypt",
        s_affil,
    ))
    # Subtle IEEE rule under title block
    rule = Table([[""]], colWidths=[full_w])
    rule.setStyle(TableStyle([("LINEBELOW", (0, 0), (-1, -1), 0.6, colors.HexColor("#666666"))]))
    story.append(rule)
    story.append(NextPageTemplate("TwoCol"))
    story.append(FrameBreak())

    # ---- PAGE 1 LEFT & RIGHT COLUMNS ----
    story.append(Paragraph(
        "<b><i>Abstract</i>—Interactive botanical simulations frequently rely on pre-authored static 3D meshes and ad-hoc timers that cannot represent coupled physiological dynamics or continuous morphological adaptation. This paper presents <i>Virtual Plant Caretaker</i>, a real-time 3D Functional–Structural Plant Model (FSPM) built in Unity 6.7 LTS (6000.7.0f1) with the Universal Render Pipeline (URP 17.7.0 Forward+). Every botanical mesh, foliage shader, particle texture, soil surface, and 44.1 kHz spatial audio cue is procedurally generated in C# and HLSL with zero downloaded plant models. A five-variable coupled ordinary differential equation (ODE) solver (RK4 and Forward Euler) with a six-state hysteresis finite-state machine drives three distinct species—Sunburst Herb, Desert Succulent, and Shade Orchid—whose stems, leaves, rosettes, and blossoms rebuild dynamically across three LOD tiers. Evaluation across 30 scientific scenarios (30/30 PASS), 12 solver comparisons (805×–101,739× RK4 SSE reduction), 14 raycast cases (100% accuracy, 0.0808 ms mean latency), and 18 standalone Windows DX11 scaling runs (147,488 focused frames; 253.76 FPS for 9 active plants) demonstrates high numerical fidelity and real-time interactivity.</b>",
        s_abs,
    ))
    story.append(Paragraph(
        "<b><i>Index Terms</i>—Functional–Structural Plant Modeling (FSPM), procedural 3D geometry, Runge–Kutta ODE simulation, Unity URP Forward+, real-time interactive multimedia.</b>",
        s_abs,
    ))

    story.append(Paragraph("I. INTRODUCTION", s_sec))
    story.append(Paragraph(
        "Real-time botanical simulation bridges computational biology, procedural computer graphics, and interactive virtual environments. However, many educational and entertainment plant applications substitute biological dynamics with static imported meshes swapped at fixed wall-clock timers. Such asset-only pipelines fail to capture nonlinear interactions among soil moisture, photosynthetic irradiance, nutrient depletion, toxicity stress, and phototropic morphology.",
        s_body0,
    ))
    story.append(Paragraph(
        "To address this gap, we developed <i>Virtual Plant Caretaker</i> for AASTMT ECE5702 (Topic 02) as a five-member modular software system in Unity 6.7 LTS (6000.7.0f1) and URP 17.7.0 Forward+. Our objectives are fourfold: (1) formulate and integrate a coupled five-variable physiological ODE system with hysteresis lifecycle transitions across three contrasting species; (2) synthesize 100% procedural multi-species 3D meshes and a custom URP Forward+ foliage wind shader without external plant models; (3) provide responsive 3D raycast care mechanics, dynamic 24-hour lighting/weather, PBR soil wetness, and equal-power spatial 3D audio; and (4) validate biological realism and real-time performance through controlled Proposed-vs.-Baseline split-viewport experiments and automated benchmarks.",
        s_body,
    ))
    story.append(Paragraph(
        "<b>Scope Disclaimer:</b> This work is strictly an interactive multimedia graphics and simulation engineering study. Consistent with course guidelines, no clinical, medical, or therapeutic stress-reduction claims are made.",
        s_body,
    ))

    story.append(Paragraph("II. RELATED WORK", s_sec))
    story.append(Paragraph(
        "Foundational algorithmic botany was established by Prusinkiewicz and Lindenmayer through parametric L-systems linking rewriting grammars to branching topologies [1]. Modern Functional–Structural Plant Models (FSPMs) couple physiological transport and carbon allocation with explicit 3D organ architecture [2], yet full biophysical FSPMs typically execute offline rather than at interactive frame rates.",
        s_body0,
    ))
    story.append(Paragraph(
        "In real-time graphics, twist-free tubular stem construction uses parallel-transport quaternion frames rather than singular Frenet–Serret frames [4], while interactive foliage lighting combines vertex wind animation, view-dependent translucency, and clustered lighting in modern deferred/Forward+ pipelines [5], [6]. Numerical integration of stiff or accelerated dynamical systems benefits substantially from fourth-order Runge–Kutta (RK4) sub-stepping over first-order Euler methods [3]. Our system unifies these principles inside a live, zero-external-model Unity 6.7 LTS interactive greenhouse.",
        s_body,
    ))

    story.append(Paragraph("III. SYSTEM ARCHITECTURE &amp; METHODOLOGY", s_sec))
    story.append(Paragraph(
        "The application is organized into five decoupled C#/HLSL subsystems communicating strictly through read-only properties, events, and safe <font face='Courier' size='8'>MaterialPropertyBlock</font> contracts, ensuring independent branch development and conflict-free integration.",
        s_body0,
    ))

    story.append(Paragraph("A. Coupled ODE/RK4 Physiology &amp; Hysteresis FSM (Member 1 — Roaa Ahmed Omran, 221005006)", s_sub))
    story.append(Paragraph(
        "Each plant evolves a continuous state vector <b>x</b>(<i>t</i>) = [<i>M</i>, <i>L</i>, <i>N</i>, <i>H</i>, <i>G</i>]<super>T</super>, with moisture <i>M</i>, light <i>L</i>, nutrients <i>N</i>, health <i>H</i> in [0, 1], and cumulative growth <i>G</i> in [0, <i>G</i><sub>max</sub>] (<i>G</i><sub>max</sub> = 1.25, normalized <i>g</i> = <i>G</i>/<i>G</i><sub>max</sub>). Band suitability <i>S<sub>z</sub></i>(<i>z</i>) equals 1 inside species-specific optimal bounds [<i>z</i><sub>min</sub>, <i>z</i><sub>max</sub>] and decays linearly outside with margin 0.22. The implemented coupled ODEs in <font face='Courier' size='8'>PlantSimulation.cs</font> are:",
        s_body0,
    ))
    story.append(Spacer(1, 2))
    story.append(make_rl_image(eq1_path, target_w_in=3.48))
    story.append(Spacer(1, 2))
    story.append(Paragraph(
        "where <i>S</i><sub>avg</sub> = (<i>S<sub>M</sub></i> + <i>S<sub>L</sub></i> + <i>S<sub>N</sub></i>)/3 and <i>σ</i> sums weighted drought, overwatering (<i>M</i> &gt; <i>M</i><sub>over</sub>), low-light, low-nutrient, and delayed light-scorch stresses; growth pauses when <i>H</i> ≤ <i>H</i><sub>wilt</sub> or <i>σ</i> ≥ 0.35. Frames split Δ<i>t</i> into equal sub-steps capped at <i>h</i><sub>max</sub> = 0.05 s (up to 2,000 steps/frame), supporting runtime switching between RK4 (default) and Forward Euler at 1×, 10×, and 60× speeds. Discrete care actions apply instantaneous impulses: Water (+0.26 <i>M</i> Herb/Orchid, +0.20 Succulent, plus overwatering shock), Fertilize (+0.28 <i>N</i>, −0.03 <i>H</i> burn if <i>N</i> &gt; 0.95), and Prune (+0.12 <i>H</i> and −0.08 <i>M</i> relief when overwatered).",
        s_body0,
    ))
    story.append(Paragraph(
        "A six-state deterministic FSM (<font face='Courier' size='8'>PlantStateMachine.cs</font>) governs <i>Seedling</i>, <i>Vegetative</i> (<i>G</i> ≥ 0.22), <i>Budding</i> (<i>G</i> ≥ 0.55; 0.50 Orchid), <i>Blooming</i> (<i>G</i> ≥ 0.85; 0.75 Orchid), <i>Wilting</i> (<i>H</i> ≤ 0.42), and <i>Dormant</i> (<i>H</i> ≤ 0.16) with ±0.03 hysteresis (exiting Dormant only above 0.19 and Wilting above 0.53) to eliminate threshold chatter. Three ScriptableObject profiles (<font face='Courier' size='8'>HerbConfig</font>, <font face='Courier' size='8'>SucculentConfig</font>, <font face='Courier' size='8'>OrchidConfig</font>) differentiate biology: Desert Succulent tolerates drought (<i>M</i><sub>opt</sub> = 0.12–0.55, <i>M</i><sub>crit</sub> = 0.06) but incurs a 3.0× root-rot decay penalty above <i>M</i> = 0.75, while Shade Orchid favors higher moisture (0.50–0.85) and suffers 1.2× scorch decay when <i>L</i> &gt; 0.85 persists for 6 s. Atomic temp-file JSON serialization (<font face='Courier' size='8'>PlantSaveSystem.cs</font>) persists all species, FSM logs, solver choice, and clock time.",
        s_body,
    ))

    # Transition cleanly to Page 2 (FigTopPage) — let natural flow place Fig 1 on top of Page 2!
    # Wait: ReportLab PageTemplate switches on next page break automatically via NextPageTemplate("FigTopPage") already set on Page 1!
    # So we must put the spanning Fig. 1 at the START of Page 2's top_span frame, then switch to TwoCol for Pages 3-4!
    # Let's check: how much content fits on Page 1? Right now we have Abstract + Intro + Related Work + Section III.A.
    # Let's place Section III.B on Page 1 right column too if there is space, or let's use exact FrameBreak after III.A or let's test the exact layout!
    # Actually, putting Fig. 1 spanning top of Page 2 is super clean if we end Page 1 right after III.B (or III.A) — let's include III.B here and check Page 1 fill via pypdfium2!

    story.append(Paragraph("B. Procedural FSPM Geometry &amp; URP Forward+ Shader (Member 2 — Ahmed Khalid, 231005397)", s_sub))
    story.append(Paragraph(
        "<font face='Courier' size='8'>ProceduralPlantMesh.cs</font> synthesizes three species silhouettes in C# with three submeshes (0=Stem, 1=Leaves, 2=Petals) and zero imported models: (i) <i>Sunburst Herb</i> builds a monopodial tapered stem, golden-angle (137.508°) phyllotactic branches, arched leaves, and a radial flower crown; (ii) <i>Desert Succulent</i> constructs a compact 3D volumetric wedge rosette and apical flower spire; and (iii) <i>Shade Orchid</i> generates basal strap leaves and an arching inflorescence with bilateral labellum blossoms. Stems use twist-free parallel-transport quaternion frames [4] bending smoothly toward Member 1's intensity-weighted <font face='Courier' size='8'>DominantLightDir</font>. Three camera-distance LOD tiers (LOD0–LOD2) reduce triangle counts by 64.5%–85.8% while maintaining 0.000000 max normal error and rim-safe wilting droop.",
        s_body0,
    ))
    story.append(Paragraph(
        "Our custom four-pass HLSL shader (<font face='Courier' size='8'>FoliageWindURP.shader</font>: <font face='Courier' size='8'>UniversalForward</font>, <font face='Courier' size='8'>ShadowCaster</font>, <font face='Courier' size='8'>DepthOnly</font>, <font face='Courier' size='8'>DepthNormals</font>) uses <font face='Courier' size='8'>Cull Back</font> on double-sided blades, vertex-height-weighted wind sway, health/chlorosis tinting, view-dependent subsurface translucency, and URP 17.7 Forward+ clustered lighting (<font face='Courier' size='8'>_CLUSTER_LIGHT_LOOP</font> with <font face='Courier' size='8'>LIGHT_LOOP_BEGIN/END</font>) so overhead spotlights illuminate foliage accurately on PC.",
        s_body,
    ))

    story.append(KeepTogether([
        make_rl_image(comp_path, target_w_in=3.50, max_h_in=3.10),
        Paragraph(
            "<b>Fig. 1.</b> Runtime 1920×1080 captures of <i>Virtual Plant Caretaker</i> (Unity 6.7 LTS, URP 17.7 Forward+, 4× MSAA): (a) all three 100% procedural species in full Blooming maturity; (b) midnight Overcast greenhouse illuminated by the URP Forward+ overhead Grow Lamp with soft circular bokeh dust motes; and (c) Lecture-6 synchronized Split-Viewport comparison contrasting Proposed ODE (Left) vs. Baseline (Right).",
            s_cap,
        ),
    ]))

    # ---- PAGE 2 COLUMNS ----
    story.append(Paragraph("C. 3D Raycast Care Tools, VFX &amp; Camera (Member 3 — Omar Abdel Nasser, 221006892)", s_sub))
    story.append(Paragraph(
        "<font face='Courier' size='8'>GardenInteractionController.cs</font> implements Unity 6 New Input System screen-to-world inverse-projection raycasting across multi-plant colliders, supporting Water (Key 1), Fertilize (Key 2), Prune (Key 3), and direct Grow Lamp toggling (Key 4). Biological stage rules reject pruning on Seedlings (<font face='Courier' size='8'>InvalidStage</font>), per-tool cooldowns throttle spam, and a HUD guard (<font face='Courier' size='8'>PointerOverUI</font>) prevents click bleed-through. Procedural URP burst VFX (<font face='Courier' size='8'>CareFeedbackVFX.cs</font>) and diegetic glow rings confirm every hit, while <font face='Courier' size='8'>CameraOrbitController.cs</font> applies frame-rate-independent exponential damping across Overview and Close-Up modes.",
        s_body0,
    ))

    story.append(Paragraph("D. Dynamic Environment, PBR Soil &amp; Spatial Audio (Member 4 — Hazem Taha, 221006723)", s_sub))
    story.append(Paragraph(
        "<font face='Courier' size='8'>DayNightCycle.cs</font> simulates a 24-hour solar/lunar trajectory with <font face='Courier' size='8'>Sunny</font> (1.00), <font face='Courier' size='8'>PartlyCloudy</font> (0.65), and <font face='Courier' size='8'>Overcast</font> (0.35) weather attenuation, dynamically feeding effective irradiance, wind strength, and dominant light vectors to M1/M2. An overhead <font face='Courier' size='8'>GrowLampRig</font> adds +0.58 photosynthetic light via an emissive bulb and Forward+ spotlight. Per-pot <font face='Courier' size='8'>SoilWetnessController.cs</font> darkens albedo and raises PBR smoothness via MPB-safe <font face='Courier' size='8'>GetPropertyBlock</font> updates, <font face='Courier' size='8'>GreenhouseAtmosphereVFX.cs</font> emits soft-disc dust motes, and <font face='Courier' size='8'>GardenAudioManager.cs</font> synthesizes 44.1 kHz PCM day/night ambient tracks (equal-power crossfade) plus spatialized 3D care SFX.",
        s_body0,
    ))

    story.append(Paragraph("E. Controlled Baseline, Split View, HUD &amp; Benchmarks (Member 5 — Bassel Adel, 221004095)", s_sub))
    story.append(Paragraph(
        "To isolate the value of physiological regulation, <font face='Courier' size='8'>BaselinePlantModel.cs</font> implements an unregulated fixed-growth comparator lacking overwatering toxicity, nutrient leaching, and scorch penalties. <font face='Courier' size='8'>SplitViewportController.cs</font> partitions the viewport via dual <font face='Courier' size='8'>Camera.rect</font> regions (Left Proposed [0.0, 0.5], Right Baseline [0.5, 1.0]) with synchronized care and zero duplicate <font face='Courier' size='8'>AudioListener</font> leaks. <font face='Courier' size='8'>GardenHUD.cs</font> and <font face='Courier' size='8'>MainMenuOverlay.cs</font> provide a responsive Full HD dashboard, live <i>M</i>(<i>t</i>)/<i>H</i>(<i>t</i>) mini-graph, instant same-frame Settings toggles, and isolated benchmark runners (<font face='Courier' size='8'>BenchmarkRunner.cs</font>, <font face='Courier' size='8'>RuntimeProfiler.cs</font>).",
        s_body0,
    ))

    story.append(Paragraph("IV. EXPERIMENTAL EVALUATION &amp; RESULTS", s_sec))
    story.append(Paragraph(
        "All quantitative evaluations were executed directly in Unity 6.7 LTS (6000.7.0f1) via headless batchmode verification and standalone Windows x64 DirectX 11 builds, with all 12 IEEE plots reproduced deterministically by <font face='Courier' size='8'>Results/reproduce_all_figures.py</font>.",
        s_body0,
    ))

    # Table I: 3-Species Configs & Procedural Geometry
    story.append(KeepTogether([
        Paragraph("TABLE I. THREE-SPECIES BANDS &amp; PROCEDURAL BLOOMING GEOMETRY (54/54 PASS)", s_tcap),
        make_ieee_table(
            [
                ["Species", "Opt. M", "Opt. L", "LOD0 (v/t)", "LOD2 (v/t)", "Red.", "Reb."],
                ["Herb", "0.35–0.75", "0.35–0.95", "2242/2966", "428/420", "85.8%", "2.10 ms"],
                ["Succulent", "0.12–0.55", "0.55–1.00", "1161/1782", "452/632", "64.5%", "0.98 ms"],
                ["Orchid", "0.50–0.85", "0.25–0.85", "1199/1467", "327/320", "78.2%", "0.96 ms"],
            ],
            [0.58, 0.50, 0.50, 0.58, 0.48, 0.40, 0.50],
            font_size=6.8,
        ),
        Spacer(1, 3),
    ]))

    story.append(Paragraph("A. Biological Realism &amp; Proposed vs. Baseline Ablation", s_sub))
    story.append(Paragraph(
        "The automated Scientific 10 suite executes 10 biological protocols across all 3 species (30 total runs; <b>30/30 PASS</b>, 6/6 SHA-256 matched care schedules). Under optimal care, all species progress cleanly from Seedling to Blooming (<i>H</i> = 1.000, <i>G</i> = 1.139–1.250). Under matched overwatering (22 identical watering events), the Proposed ODE captures root-rot toxicity and nutrient leaching across all three species (collapsing to <i>Dormant</i>, <i>H</i> = 0.000, <i>G</i> = 0.161–0.185), whereas the unregulated Baseline ignores saturation and falsely blooms (<i>H</i> = 1.000, <i>G</i> = 0.888–0.941), as detailed in Table II and Fig. 2.",
        s_body0,
    ))

    # Table II: Proposed vs Baseline Overwatering
    story.append(KeepTogether([
        Paragraph("TABLE II. MATCHED-SCHEDULE OVERWATERING ABLATION (30/30 SCIENTIFIC SUITE PASS)", s_tcap),
        make_ieee_table(
            [
                ["Species", "Model", "Final State", "M_end", "H_end", "G_end"],
                ["Sunburst Herb", "Proposed ODE", "Dormant", "0.985", "0.000", "0.185"],
                ["Sunburst Herb", "Baseline", "Blooming*", "0.989", "1.000", "0.938"],
                ["Desert Succulent", "Proposed ODE", "Dormant", "0.992", "0.000", "0.164"],
                ["Desert Succulent", "Baseline", "Blooming*", "0.989", "1.000", "0.888"],
                ["Shade Orchid", "Proposed ODE", "Dormant", "0.982", "0.000", "0.161"],
                ["Shade Orchid", "Baseline", "Blooming*", "0.989", "1.000", "0.941"],
            ],
            [0.92, 0.72, 0.62, 0.42, 0.42, 0.44],
            font_size=7.0,
        ),
        Paragraph("<i>*Baseline falsely reaches Blooming by ignoring overwatering root-rot and leaching.</i>", s_cap),
    ]))

    # Fig 2: Proposed vs Baseline Ablation
    story.append(KeepTogether([
        make_rl_image(PLOTS_DIR / "fig02_proposed_vs_baseline_ablation.png", target_w_in=3.48, max_h_in=2.10),
        Paragraph(
            "<b>Fig. 2.</b> Controlled Proposed ODE vs. Baseline trajectories under matched optimal and overwatering schedules (SHA-256 verified inputs), demonstrating authentic root-rot collapse only in the Proposed model.",
            s_cap,
        ),
    ]))

    story.append(Paragraph("B. Numerical Integration Fidelity (Euler vs. RK4)", s_sub))
    story.append(Paragraph(
        "Across 12 controlled 60× accelerated runs (3 species × 2 sub-steps: 0.05 s and 0.25 s; 181 canonical samples, 905 scalar comparisons vs. an ultra-fine reference), RK4 preserves exact FSM transition sequences while reducing aggregate sum-of-squared error (SSE) by <b>805× to 101,739×</b> relative to Forward Euler (Table III, Fig. 3). At the default <i>h</i><sub>max</sub> = 0.05 s, RK4 achieves 9.49×10<super>−11</super>–7.99×10<super>−10</super> SSE with negligible CPU overhead (&lt;24 ms for 180 s of simulated time).",
        s_body0,
    ))

    # Table III: Euler vs RK4
    story.append(KeepTogether([
        Paragraph("TABLE III. FORWARD EULER VS. RK4 ACCURACY AT 60× ACCELERATION (12 RUNS)", s_tcap),
        make_ieee_table(
            [
                ["Species", "h_max", "Euler SSE", "RK4 SSE", "SSE Gain", "Max Err (RK4)"],
                ["Herb", "0.05 s", "7.69e-07", "9.49e-11", "8,099×", "1.07e-06"],
                ["Herb", "0.25 s", "1.95e-05", "1.92e-10", "101,739×", "1.91e-06"],
                ["Succulent", "0.05 s", "6.43e-07", "7.99e-10", "805×", "2.80e-06"],
                ["Succulent", "0.25 s", "1.80e-05", "7.97e-10", "22,522×", "3.87e-06"],
                ["Orchid", "0.05 s", "8.70e-07", "6.43e-10", "1,352×", "1.61e-06"],
                ["Orchid", "0.25 s", "2.36e-05", "7.41e-10", "31,819×", "3.87e-06"],
            ],
            [0.62, 0.42, 0.62, 0.62, 0.58, 0.68],
            font_size=6.9,
        ),
        Spacer(1, 3),
    ]))

    # Fig 3: Euler vs RK4
    story.append(KeepTogether([
        make_rl_image(PLOTS_DIR / "fig10_euler_vs_rk4_sse.png", target_w_in=3.48, max_h_in=2.05),
        Paragraph(
            "<b>Fig. 3.</b> Log-scale aggregate SSE comparison of Forward Euler versus 4th-order RK4 across all three species and sub-step sizes at 60× acceleration.",
            s_cap,
        ),
    ]))

    story.append(Paragraph("C. Procedural Geometry, Raycast Accuracy &amp; Standalone DX11 Scaling", s_sub))
    story.append(Paragraph(
        "Member 2's geometry matrix passed <b>54/54</b> configurations (3 species × 6 FSM states × 3 LODs) with 0.000000 max unit-normal error and 0.96–2.10 ms warm LOD0 rebuild latency (Table I). Member 3's raycast suite achieved <b>14/14 (100.0%)</b> accuracy across all species hits, Seedling prune rejections, cooldown blocks, sky misses, and HUD guard checks, with <b>0.0808 ms</b> mean latency (0.3332 ms max).",
        s_body0,
    ))
    story.append(Paragraph(
        "Real graphical rendering performance was benchmarked in a standalone Windows x64 DirectX 11 build across 18 runs (1, 3, and 9 active procedural plants × Auto-LOD vs. LOD0-Forced × 3 replications of 5 s warm-up + 30 s measurement; <b>147,488 focused frames</b> total). As reported in Table IV and Fig. 4, even 9 concurrent plants sustain <b>253.76 FPS</b> under Auto-LOD (P95 = 5.24 ms) and <b>246.23 FPS</b> at forced LOD0 (P95 = 5.50 ms)—exceeding the 60 FPS real-time target by over 4× while Auto-LOD lowers active plant triangles by 42.9% (16,689 to 9,522).",
        s_body,
    ))

    # Table IV: Standalone DX11 Scaling
    story.append(KeepTogether([
        Paragraph("TABLE IV. STANDALONE WINDOWS DX11 SCALING (18 RUNS, 147,488 FRAMES)", s_tcap),
        make_ieee_table(
            [
                ["Condition", "Plant Tris", "Mean FPS", "1% Low", "Mean ms", "P95 ms"],
                ["1 Plant (Auto-LOD)", "730", "295.76", "171.52", "3.39", "4.52"],
                ["1 Plant (LOD0 Forced)", "1,387", "284.52", "161.31", "3.51", "4.91"],
                ["3 Plants (Auto-LOD)", "3,174", "285.34", "172.15", "3.52", "4.74"],
                ["3 Plants (LOD0 Forced)", "5,563", "273.04", "150.03", "3.66", "5.13"],
                ["9 Plants (Auto-LOD)", "9,522", "253.76", "131.69", "3.95", "5.24"],
                ["9 Plants (LOD0 Forced)", "16,689", "246.23", "120.06", "4.06", "5.50"],
            ],
            [1.12, 0.52, 0.50, 0.48, 0.46, 0.46],
            font_size=6.9,
        ),
        Spacer(1, 3),
    ]))

    # Fig 4: Standalone DX11 LOD Scaling
    story.append(KeepTogether([
        make_rl_image(PLOTS_DIR / "fig12_standalone_lod_scaling.png", target_w_in=3.48, max_h_in=2.05),
        Paragraph(
            "<b>Fig. 4.</b> Real standalone Windows x64 DX11 rendering throughput (mean FPS, 1% low, and P95 frame time) across 1, 3, and 9 procedural plants under Auto-LOD vs. LOD0-Forced (18 runs, 147,488 focused frames).",
            s_cap,
        ),
    ]))

    # Fig 5: M3 Interaction Accuracy & Latency
    story.append(KeepTogether([
        make_rl_image(PLOTS_DIR / "fig11_m3_interaction_accuracy_latency.png", target_w_in=3.48, max_h_in=1.95),
        Paragraph(
            "<b>Fig. 5.</b> Member 3 3D raycast interaction verification across 14 cases (100.0% accuracy, 0.0808 ms mean latency, zero HUD pass-through).",
            s_cap,
        ),
    ]))

    # Table V: 5-Member Verification & CI Matrix
    story.append(KeepTogether([
        Paragraph("TABLE V. FIVE-MEMBER SUBSYSTEM OWNERSHIP &amp; CI VERIFICATION MATRIX", s_tcap),
        make_ieee_table(
            [
                ["Member (ID)", "Subsystem", "Verified Gate / Metric"],
                ["R. Omran (221005006)", "M1 ODE/RK4 & FSM", "8/8 SelfTest PASS; atomic JSON"],
                ["A. Khalid (231005397)", "M2 FSPM & URP Shader", "54/54 PASS; 0.000 normal err"],
                ["O. Nasser (221006892)", "M3 Raycast, VFX, Cam", "6/6 prefabs; 14/14 (0.081 ms)"],
                ["H. Taha (221006723)", "M4 Env, Soil, Audio", "4/4 prefabs; Forward+ lamp"],
                ["B. Adel (221004095)", "M5 Split, HUD, Bench", "30/30 Sci; 18/18 DX11; 12 figs"],
            ],
            [1.14, 1.05, 1.35],
            font_size=6.8,
        ),
        Spacer(1, 3),
    ]))

    story.append(Paragraph("V. LIMITATIONS, PROVENANCE &amp; AI DISCLOSURE", s_sec))
    story.append(Paragraph(
        "<b>Technical Limitations:</b> (1) Soil moisture and root-rot are modeled as lumped 0-D compartments rather than 3-D Richards-equation transport; (2) leaf surfaces rely on procedural vertex coloration and custom URP HLSL lighting rather than scanned micro-venation maps; (3) hardware <font face='Courier' size='8'>FrameTiming.gpuFrameTime</font> is unavailable on certain integrated DX11 drivers, so primary scaling metrics report focused wall-clock DX11 frame timings (with a 5,000 ms outlier guard in <font face='Courier' size='8'>RuntimeProfiler.cs</font>); and (4) HMD stereo VR deployment and human-subject usability trials remain future work.",
        s_body0,
    ))
    story.append(Paragraph(
        "<b>Procedural Provenance &amp; AI-Assisted Development Disclosure:</b> All 3D botanical geometry, foliage shaders, PBR textures, particle textures, and 44.1 kHz PCM audio clips are 100% original procedural code (zero external 3D plant models). AI coding assistants (Google Antigravity, Claude, and ChatGPT) were used transparently for boilerplate C#/HLSL scaffolding, Unity 6.7 LTS / URP 17.7 API migration checks, CI/CD test harness authoring, and editorial review. All mathematical equations, algorithms, shaders, prefabs, and benchmark measurements were independently compiled, visually inspected, and quantitatively verified in Unity 6000.7.0f1 by the five student authors.",
        s_body,
    ))

    story.append(FrameBreak())
    story.append(Paragraph("VI. CONCLUSION", s_sec))
    story.append(Paragraph(
        "<i>Virtual Plant Caretaker</i> demonstrates that a fully procedural, multi-species FSPM greenhouse—combining coupled RK4/Euler ODE physiology, hysteresis lifecycle control, parallel-transport 3D geometry, URP 17.7 Forward+ foliage shading, 3D raycast care, dynamic lighting/spatial audio, and live Split-View model ablation—can execute cleanly above 246 FPS for 9 active plants on desktop DX11 hardware. Automated two-tier CI/CD, 30/30 scientific benchmark verification, and 12 one-command reproducible IEEE figures establish a rigorous engineering foundation for future VR greenhouse extensions.",
        s_body0,
    ))

    story.append(Paragraph("REFERENCES", s_sec))
    refs = [
        "[1] P. Prusinkiewicz and A. Lindenmayer, <i>The Algorithmic Beauty of Plants</i>. New York, NY, USA: Springer-Verlag, 1990.",
        "[2] T. M. DeJong, D. Da Silva, J. Vos, and A. J. Escobar-Gutiérrez, \"Using functional–structural plant models to study, understand and integrate plant development and ecophysiology,\" <i>Annals of Botany</i>, vol. 108, no. 6, pp. 987–989, Nov. 2011.",
        "[3] J. C. Butcher, <i>Numerical Methods for Ordinary Differential Equations</i>, 3rd ed. Chichester, U.K.: Wiley, 2016.",
        "[4] A. J. Hanson and H. Ma, \"Parallel transport approach to curve framing,\" Indiana Univ., Bloomington, IN, USA, Tech. Rep. TR425, 1995.",
        "[5] T. Akenine-Möller, E. Haines, and N. Hoffman, <i>Real-Time Rendering</i>, 4th ed. Boca Raton, FL, USA: CRC Press, 2018.",
        "[6] Unity Technologies, \"Universal Render Pipeline (URP) 17.7 Forward+ Rendering Documentation — Unity 6.7 LTS,\" 2025. [Online]. Available: <br/>https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.7/manual/",
    ]
    for r in refs:
        story.append(Paragraph(r, s_ref))

    doc.build(story)

    # Render every page to PNG via pypdfium2 for mandatory visual QA
    import pypdfium2 as pdfium
    pdf = pdfium.PdfDocument(str(pdf_path))
    n_pages = len(pdf)
    print(f"Generated {pdf_path} | pages={n_pages} | size={pdf_path.stat().st_size / 1024:.1f} KB")
    for p in QA_DIR.glob("page_*.png"):
        p.unlink()
    for i in range(n_pages):
        page = pdf[i]
        bmp = page.render(scale=2.0)
        pil_im = bmp.to_pil()
        out_png = QA_DIR / f"page_{i + 1}.png"
        pil_im.save(out_png)
        print(f"  Rendered {out_png.name} ({pil_im.width}x{pil_im.height})")
    pdf.close()
    return pdf_path


if __name__ == "__main__":
    build_paper()
