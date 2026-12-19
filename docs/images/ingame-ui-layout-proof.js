// Offline layout proof for the in-game interface: the classroom status rail, the scene ticket and
// the dialogue column's caption band. NOT a Unity render — it proves rect math and text fit only.
//
// Real evidence for issue #48 is the Game View capture in the visual-capture CI job; this script
// exists so a wrapped line or an out-of-page edge is caught before Unity is even opened. It
// mirrors the normalised rects in:
//   Assets/Scripts/UI/ClassroomHudView.cs        (status rail)
//   Assets/Scripts/Prototype/PrototypeSceneBootstrap.cs  (scene ticket)
//   Assets/Scripts/Prototype/DialoguePresenter.cs        (caption band, choice rows, column)
// including Unity's bottom-left anchor convention, CanvasScaler ScreenMatchMode.Expand at the
// shared 1600x900 reference, and legacy UGUI greedy wrapping.
//
// Two runtime states are drawn separately, because they never coexist: the rail is hidden while
// the dialogue column owns the screen (ClassroomHudRules.IsOwed / IsFrontEndBlocked).
//   classroom — backdrop + scene ticket + status rail
//   dialogue  — backdrop + dialogue column with its caption band
// Each state is rendered at 1600x900 and 1280x720 (two device resolutions, per issue #48).
//
// Usage: node ingame-ui-layout-proof.js [outDir]
// Dependencies (not committed): npm i @napi-rs/canvas @expo-google-fonts/noto-sans-sc @expo-google-fonts/noto-serif-sc
// Run from the directory that has node_modules:
//   node docs/images/ingame-ui-layout-proof.js /tmp/out
const fs = require('fs');
const { createCanvas, GlobalFonts } = require('@napi-rs/canvas');

const fontRoot = require.resolve('@expo-google-fonts/noto-sans-sc/package.json').replace('/package.json', '');
const serifRoot = require.resolve('@expo-google-fonts/noto-serif-sc/package.json').replace('/package.json', '');
GlobalFonts.registerFromPath(`${fontRoot}/400Regular/NotoSansSC_400Regular.ttf`, 'SansSC');
GlobalFonts.registerFromPath(`${serifRoot}/400Regular/NotoSerifSC_400Regular.ttf`, 'SerifSC');

const outDir = process.argv[2] || '.';

// VisualIdentity tokens (Assets/Scripts/UI/Design/VisualIdentity.cs), hex verbatim.
const C = {
  backdrop: '#0C0C08', paper: '#201E15', paperShade: '#2A271D', ink: '#EEE6D0',
  mutedInk: '#A9A18E', dimInk: '#6D685C', rule: '#4A4536', ochre: '#D99A2B',
  oxblood: '#8C3A30', tape: '#E9DFBF', dialoguePanel: 'rgba(12,12,8,0.965)',
  speech: '#F3EEE4',
  pencil: ['#8C3A30', '#3F4A6B', '#EEE6D0', '#5F6B4A', '#D99A2B'],
};
const ORDER = ['Physique', 'Psyche', 'Intellect', 'Perception', 'Imagination'];
const NAMES = { Physique: '体魄', Psyche: '精神', Intellect: '智性', Perception: '感知', Imagination: '想象' };
const VESSEL = { Physique: 'Square', Psyche: 'Circle', Intellect: 'Triangle', Perception: 'Diamond', Imagination: 'Hexagon' };

// Proof state: the post-confirmation classroom — build confirmed (5/4/0/0/0), opening finished.
const build = { Physique: 5, Psyche: 4, Intellect: 0, Perception: 0, Imagination: 0 };
const levelLine = '等级 1 / 5';
const experienceLine = '经验 0 / 100';
const protagonistName = '【占位】未命名的学生';

const spaceOut = (value) => {
  let out = '';
  for (let i = 0; i < value.length; i++) {
    out += value[i];
    const c = value.charCodeAt(i);
    const next = value.charCodeAt(i + 1);
    if (c >= 0x2e80 && c <= 0x9fff && next >= 0x2e80) out += '\u2009';
  }
  return out;
};

function drawScene(width, height, outPath, state) {
  const canvas = createCanvas(width, height);
  const ctx = canvas.getContext('2d');
  const problems = [];
  // CanvasScaler ScreenMatchMode.Expand: one uniform scale, letterboxed to the reference.
  const uiScale = Math.min(width / 1600, height / 900);

  const frame = (x0, y0, x1, y1, parent) => {
    const p = parent || { x: 0, y: 0, w: 1, h: 1 };
    return { x: p.x + x0 * p.w, y: p.y + y0 * p.h, w: (x1 - x0) * p.w, h: (y1 - y0) * p.h };
  };
  const sub = (f, x0, y0, x1, y1) => frame(x0, y0, x1, y1, f);
  const px = (r) => ({ x: r.x * width, y: (1 - r.y - r.h) * height, w: r.w * width, h: r.h * height });

  const fill = (r, color, alpha) => {
    const p = px(r);
    ctx.save();
    if (alpha !== undefined) ctx.globalAlpha = alpha;
    ctx.fillStyle = color;
    ctx.fillRect(p.x, p.y, p.w, p.h);
    ctx.restore();
  };
  const rotateRect = (r, degrees, color) => {
    const p = px(r);
    ctx.save();
    ctx.translate(p.x + p.w / 2, p.y + p.h / 2);
    ctx.rotate((degrees * Math.PI) / 180);
    ctx.fillStyle = color;
    ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h);
    ctx.restore();
  };

  function wrapPixels(value, maxWidth) {
    const lines = [];
    let line = '';
    for (const ch of value) {
      const candidate = line + ch;
      if (ctx.measureText(candidate).width > maxWidth && line !== '') {
        lines.push(line);
        line = ch;
      } else {
        line = candidate;
      }
    }
    lines.push(line);
    return lines;
  }

  function text(r, value, size, color, opts = {}) {
    const { align = 'left', valign = 'middle', serif = false, lineHeight = 1.2, name = 'text', maxLines = null } = opts;
    if (value === '') return;
    const p = px(r);
    const fontSize = Math.max(1, size * uiScale);
    ctx.font = `${fontSize}px "${serif ? 'SerifSC' : 'SansSC'}"`;
    ctx.fillStyle = color;
    const lines = [];
    for (const paragraph of value.split('\n')) {
      lines.push(...wrapPixels(paragraph, Math.max(1, p.w - 4 * uiScale)));
    }
    const lh = fontSize * lineHeight;
    ctx.textAlign = align === 'center' ? 'center' : align === 'right' ? 'right' : 'left';
    const x = align === 'center' ? p.x + p.w / 2 : align === 'right' ? p.x + p.w - 2 : p.x + 2;
    const blockTop = valign === 'middle' ? p.y + p.h / 2 - (lines.length * lh) / 2 : p.y;
    if (lines.length * lh > p.h + 1) {
      problems.push(`${name}: ${lines.length} lines at ${Math.round(lh)}px exceed box height ${Math.round(p.h)}px`);
    }
    if (maxLines && lines.length > maxLines) problems.push(`${name}: ${lines.length} lines > ${maxLines}`);
    lines.forEach((line, index) => {
      ctx.fillText(line, x, blockTop + lh * (index + 0.5) + lh * 0.06);
    });
    if (ctx.measureText(lines[lines.length - 1] || '').width > p.w + 1) {
      problems.push(`${name}: last line wider than box (${Math.round(p.w)}px)`);
    }
  }

  const ruleLine = (f, x0, y, x1, color, weight) => {
    const a = px(frame(x0, y, x1, y, f));
    ctx.strokeStyle = color;
    ctx.lineWidth = weight * uiScale;
    ctx.beginPath();
    ctx.moveTo(a.x, a.y);
    ctx.lineTo(a.x + a.w, a.y + 1);
    ctx.stroke();
  };

  // ---- mirror of AttributeSigil.HalfWidth (Assets/Scripts/UI/AttributeSigil.cs) ---------------
  const halfWidth = (vessel, y) => {
    const t = Math.max(-1, Math.min(1, y));
    if (vessel === 'Square') return 1;
    if (vessel === 'Circle') return Math.sqrt(Math.max(0, 1 - t * t));
    if (vessel === 'Triangle') return (1 - t) * 0.5;
    if (vessel === 'Diamond') return 1 - Math.abs(t);
    if (vessel === 'Hexagon') return Math.abs(t) <= 0.5 ? 1 : 1 - 0.8 * (Math.abs(t) - 0.5);
    throw new Error(`unknown vessel ${vessel}`);
  };
  const hash = (index, seed) => {
    const value = Math.sin(index * 12.9898 + seed * 78.233) * 43758.5453;
    return (value - Math.floor(value)) * 2 - 1;
  };
  function drawSigil(r, vessel, fillLevel, accent, seed) {
    const p = px(r);
    const reach = Math.min(p.w, p.h) * 0.5 * 0.9;
    if (reach <= 1) return;
    const cx = p.x + p.w / 2;
    const cy = p.y + p.h / 2;

    const outline = [];
    const steps = 20;
    for (let i = 0; i <= steps; i++) {
      const y = -1 + 2 * (i / steps);
      outline.push([halfWidth(vessel, y), y]);
    }
    for (let i = 1; i < steps; i++) {
      const y = 1 - 2 * (i / steps);
      outline.push([-halfWidth(vessel, y), y]);
    }
    const jittered = outline.map(([x, y], i) => [
      x + hash(i * 2 + 1, seed) * 0.04,
      y + hash(i * 2 + 2, seed) * 0.03,
    ]);

    if (fillLevel > 0.01) {
      const fillTop = -1 + 2 * Math.min(1, Math.max(0, fillLevel));
      const bands = 14;
      ctx.fillStyle = accent;
      for (let band = 0; band < bands; band++) {
        const y0 = -1 + (fillTop + 1) * (band / bands);
        const y1 = -1 + (fillTop + 1) * ((band + 1) / bands);
        const h0 = halfWidth(vessel, y0) * 0.9;
        const h1 = halfWidth(vessel, y1) * 0.9;
        if (h0 < 0.005 && h1 < 0.005) continue;
        ctx.beginPath();
        ctx.moveTo(cx - h0 * reach, cy - y0 * reach);
        ctx.lineTo(cx + h0 * reach, cy - y0 * reach);
        ctx.lineTo(cx + h1 * reach, cy - y1 * reach);
        ctx.lineTo(cx - h1 * reach, cy - y1 * reach);
        ctx.closePath();
        ctx.fill();
      }
    }

    ctx.strokeStyle = C.ink;
    ctx.lineWidth = 2.2 * uiScale;
    ctx.lineJoin = 'round';
    ctx.beginPath();
    jittered.forEach(([x, y], i) => {
      const sx = cx + x * reach;
      const sy = cy - y * reach;
      if (i === 0) ctx.moveTo(sx, sy);
      else ctx.lineTo(sx, sy);
    });
    ctx.closePath();
    ctx.stroke();
  }

  // ---- backdrop -------------------------------------------------------------
  fill(frame(0, 0, 1, 1), C.backdrop);
  // Faux classroom depth (flat bands only — this is a layout proof, not a render).
  fill(frame(0, 0, 1, 0.42), '#10100A');

  if (state === 'classroom') {
    drawTicket();
    drawRail();
  } else {
    drawDialogue();
  }

  fs.writeFileSync(outPath, canvas.toBuffer('image/png'));
  console.log(`${outPath.split('/').pop()}: uiScale ${uiScale.toFixed(2)}, ${problems.length} layout problem(s)`);
  problems.forEach((p) => console.log('  - ' + p));
  return problems.length;

  // ---- scene ticket (PrototypeSceneBootstrap.CreateInteractionPrompt) ------------------------
  function drawTicket() {
    const ticket = frame(0.018, 0.030, 0.400, 0.170);
    fill(ticket, C.paperShade, 0.93);
    fill(sub(ticket, 0, 0, 0.016, 1), C.oxblood, 0.9);
    {
      const t = px(ticket);
      ctx.strokeStyle = C.rule;
      ctx.lineWidth = 2 * uiScale;
      ctx.strokeRect(t.x + uiScale, t.y + uiScale, t.w - 2 * uiScale, t.h - 2 * uiScale);
    }
    text(sub(ticket, 0.045, 0.775, 0.96, 0.955), spaceOut('现场提示'), 12, C.ochre, { name: 'ticket overline' });
    text(sub(ticket, 0.045, 0.140, 0.96, 0.740),
      'WASD / 方向键移动 · 靠近人物或物件后按 E 互动\nF5 保存 · F9 读取 · C 角色档案',
      20, C.ink, { name: 'ticket line', lineHeight: 1.22 });
  }

  // ---- status rail (ClassroomHudView.BuildPlate) ----------------------------------------------
  function drawRail() {
  const plate = frame(0.836, 0.340, 0.976, 0.915);
  fill(plate, C.paperShade, 0.94);
  fill(sub(plate, 0, 0, 0.016, 1), C.oxblood, 0.9);
  {
    const t = px(plate);
    ctx.strokeStyle = C.rule;
    ctx.lineWidth = 2 * uiScale;
    ctx.strokeRect(t.x + uiScale, t.y + uiScale, t.w - 2 * uiScale, t.h - 2 * uiScale);
  }
  text(sub(plate, 0.055, 0.946, 0.95, 0.984), spaceOut('在校状态'), 12, C.ochre, { name: 'rail overline' });
  text(sub(plate, 0.055, 0.846, 0.95, 0.942), protagonistName, 20, C.ink, { serif: true, name: 'protagonist name' });
  text(sub(plate, 0.055, 0.806, 0.95, 0.844), levelLine, 16, C.mutedInk, { name: 'level line' });

  fill(sub(plate, 0.055, 0.788, 0.46, 0.800), C.ink, 0.14);
  fill(sub(plate, 0.055, 0.788, 0.055 + (0.46 - 0.055) * 0.2, 0.800), C.ochre);
  text(sub(plate, 0.48, 0.782, 0.95, 0.806), experienceLine, 11, C.mutedInk,
    { align: 'right', name: 'experience line' });
  fill(sub(plate, 0.055, 0.770, 0.95, 0.773), C.rule, 0.9);
  text(sub(plate, 0.055, 0.732, 0.95, 0.766), spaceOut('五项属性'), 12, C.mutedInk, { name: 'attribute overline' });

  const rowTop = 0.726;
  const rowHeight = 0.096;
  const rowGap = 0.010;
  for (let i = 0; i < 5; i++) {
    const key = ORDER[i];
    const value = build[key];
    const top = rowTop - i * (rowHeight + rowGap);
    const bottom = top - rowHeight;
    const centre = (top + bottom) / 2;
    const accent = C.pencil[i];

    drawSigil(sub(plate, 0.055, centre - 0.026, 0.175, centre + 0.026), VESSEL[key], value / 5, accent, 17 + i * 7);
    text(sub(plate, 0.205, bottom, 0.45, top), NAMES[key], 16, C.ink, { name: `row name ${key}` });
    for (let notch = 0; notch < 5; notch++) {
      const left = 0.48 + notch * 0.042;
      fill(sub(plate, left, centre - 0.009, left + 0.030, centre + 0.009),
        notch < value ? accent : C.ink, notch < value ? 0.92 : 0.16);
    }
    text(sub(plate, 0.72, bottom, 0.95, top), String(value), 36, accent,
      { serif: true, align: 'right', name: `row value ${key}` });
    fill(sub(plate, 0.055, bottom - 0.004, 0.95, bottom - 0.001), C.rule, 0.9);
  }

  fill(sub(plate, 0.055, 0.180, 0.95, 0.183), C.rule, 0.9);
  text(sub(plate, 0.055, 0.124, 0.95, 0.174), '点数已分配完', 16, C.ochre, { name: 'unspent line' });
  text(sub(plate, 0.055, 0.078, 0.95, 0.120), '技能点 0 · 洞察 0', 16, C.mutedInk, { name: 'skill line' });
  text(sub(plate, 0.055, 0.030, 0.95, 0.074), spaceOut('记录 01 · 界面占位稿'), 11, C.dimInk, { name: 'slot line' });
  }

  // ---- dialogue column (DialoguePresenter.Initialize) -----------------------------------------
  function drawDialogue() {
  const panel = frame(0.515, 0.035, 0.975, 0.965);
  fill(panel, C.dialoguePanel);
  {
    const t = px(panel);
    // DesignWidgets.AddFrame(root, ochre, 0.004): a uniform ~3px hard edge at reference scale.
    ctx.strokeStyle = 'rgba(217,154,43,0.72)';
    ctx.lineWidth = Math.max(1, 0.004 * panel.h * height);
    ctx.strokeRect(t.x + 2, t.y + 2, t.w - 4, t.h - 4);
  }
  rotateRect(sub(panel, 0.012, 0.955, 0.150, 0.995), -6, 'rgba(233,223,191,0.5)');
  text(sub(panel, 0.045, 0.91, 0.65, 0.99), '序章 · 教室', 24, C.ink, { name: 'dialogue title' });
  text(sub(panel, 0.70, 0.92, 0.80, 0.985), 'A−', 18, C.ink, { align: 'center', name: 'font down' });
  text(sub(panel, 0.82, 0.92, 0.92, 0.985), 'A+', 18, C.ink, { align: 'center', name: 'font up' });
  text(sub(panel, 0.045, 0.85, 0.95, 0.92), '检定 · 感知 2 · 成功', 18, '#E7C976', { name: 'check status' });

  // Viewport + stream (geometry from CreateScrollView; the stream itself is placeholder copy).
  const viewport = sub(panel, 0.045, 0.315, 0.955, 0.845);
  fill(viewport, 'rgba(32,30,21,0.85)');
  text(sub(viewport, 0.02, 0.62, 0.98, 0.98),
    '（对白流占位 · 以实机截图为准）\n这一行代表已经排好的对白文字，用来验证视口内的排版余量。',
    25, C.speech, { name: 'stream', valign: 'top', lineHeight: 1.3 });

  // Caption band: rule at 0.3115..0.3128, speaker 0.248..0.310, layer 0.64..0.955.
  fill(sub(panel, 0.045, 0.3115, 0.955, 0.3128), C.rule, 0.75);
  text(sub(panel, 0.045, 0.248, 0.62, 0.310), 'Q', 20, C.speech, { serif: true, name: 'speaker caption' });
  text(sub(panel, 0.64, 0.248, 0.955, 0.310), '对白', 12, C.mutedInk,
    { align: 'right', name: 'layer caption' });

  for (let i = 0; i < 4; i++) {
    const maxY = 0.245 - i * 0.061;
    const minY = maxY - 0.052;
    const choice = sub(panel, 0.045, minY, 0.955, maxY);
    fill(choice, i === 0 ? 'rgba(42,39,29,0.95)' : 'rgba(32,30,21,0.9)');
    {
      const t = px(choice);
      ctx.strokeStyle = 'rgba(217,154,43,0.42)';
      ctx.lineWidth = 2 * uiScale;
      ctx.strokeRect(t.x + 1, t.y + 1, t.w - 2, t.h - 2);
    }
    if (i === 0) {
      text(sub(choice, 0.03, 0.1, 0.97, 0.9), '（选项占位 · 以实机截图为准）', 18, C.ink,
        { name: 'choice row' });
    }
  }
  const advance = sub(panel, 0.60, 0.055, 0.955, 0.12);
  fill(advance, 'rgba(42,39,29,0.95)');
  {
    const t = px(advance);
    ctx.strokeStyle = 'rgba(217,154,43,0.42)';
    ctx.lineWidth = 2 * uiScale;
    ctx.strokeRect(t.x + 1, t.y + 1, t.w - 2, t.h - 2);
  }
  text(advance, '继续', 20, C.ink, { align: 'center', name: 'continue button' });
  }
}

let failures = 0;
for (const [label, state] of [['classroom', 'classroom'], ['dialogue', 'dialogue']]) {
  failures += drawScene(1600, 900, `${outDir}/ingame-ui-proof-${label}-1600x900.png`, state);
  failures += drawScene(1280, 720, `${outDir}/ingame-ui-proof-${label}-1280x720.png`, state);
}
process.exit(failures > 0 ? 1 : 0);
