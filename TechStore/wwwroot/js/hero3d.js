// TechStore — scène 3D du hero (three.js r187, module ES via import map).
// Carte mère ATX gaming réaliste, modèle original « TS-X1 Nexus » (aucune marque réelle) :
// socket + processeur, étage d'alimentation à ailettes, 4 barrettes DDR5 RGB, carte graphique triple ventilateur,
// dissipateurs M.2 et chipset, connecteurs ATX/EPS/SATA, zone audio, sérigraphie et pistes générées en canvas.
// Animation : balancement, parallaxe souris, ventilateurs, RGB qui respire, impulsions de données sur les pistes.
// Performance : DPR ≤ 1.5, ombres 1 lumière, géométries instanciées, pause hors écran / onglet caché,
// image fixe en prefers-reduced-motion, bouton pause (WCAG 2.2.2).
import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/RoundedBoxGeometry.js';


// Format ATX 30,5 × 24,4 cm — 1 unité = 5 cm. x : vers la droite, z : vers le bas de la carte (côté caméra).
const W = 6.1, D = 4.88, TOP = 0.05;
const VERT = 0x2ee59d;

function rng(seed) {
  return () => {
    seed |= 0; seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function init(box) {
  const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const mobile = innerWidth < 760;
  const canvas = document.createElement('canvas');
  canvas.setAttribute('aria-hidden', 'true');
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(devicePixelRatio || 1, 1.5));
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.1;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFShadowMap;
  box.prepend(canvas);
  box.classList.add('has-webgl');
  const aniso = Math.min(8, renderer.capabilities.getMaxAnisotropy());

  const scene = new THREE.Scene();
  scene.environment = studio(renderer);
  const cam = new THREE.PerspectiveCamera(32, 1, 0.1, 100);
  const visee = new THREE.Vector3(-0.35, 0.25, 0.2);
  const axe = new THREE.Vector3(0, 0.74, 0.67).normalize();

  // ── Lumières ──
  scene.add(new THREE.HemisphereLight(0xcfe9ff, 0x05140c, 0.45));
  const key = new THREE.DirectionalLight(0xffffff, 2.4);
  key.position.set(3.5, 9, 4.5);
  key.castShadow = true;
  key.shadow.mapSize.set(mobile ? 1024 : 2048, mobile ? 1024 : 2048);
  Object.assign(key.shadow.camera, { left: -4.5, right: 4.5, top: 4.5, bottom: -4.5, near: 1, far: 22 });
  key.shadow.bias = -0.0004;
  key.shadow.normalBias = 0.02;
  scene.add(key);
  const rim = new THREE.DirectionalLight(0x2ee59d, 2.2);
  rim.position.set(-6, 3, -4);
  scene.add(rim);
  const bleu = new THREE.DirectionalLight(0x60a5fa, 0.9);
  bleu.position.set(6, 2.5, -3);
  scene.add(bleu);

  // ── Matériaux ──
  const std = (o) => new THREE.MeshStandardMaterial(o);
  const mat = {
    pcbSide: std({ color: 0x0b0f0e, roughness: 0.6, metalness: 0.2 }),
    plastic: std({ color: 0x15181c, roughness: 0.72, metalness: 0.05 }),
    plastic2: std({ color: 0x2c3138, roughness: 0.65, metalness: 0.05 }),
    white: std({ color: 0xd8dde2, roughness: 0.6, metalness: 0 }),
    gunmetal: std({ color: 0x23282f, roughness: 0.34, metalness: 0.85 }),
    shroud: std({ color: 0x191d22, roughness: 0.42, metalness: 0.7 }),
    alu: std({ color: 0xa9b3bd, roughness: 0.3, metalness: 0.95 }),
    alu2: std({ color: 0x6d7782, roughness: 0.36, metalness: 0.9 }),
    nickel: std({ color: 0xc7ccd1, roughness: 0.2, metalness: 1 }),
    choke: std({ color: 0x4b525a, roughness: 0.55, metalness: 0.5 }),
    cap: std({ color: 0x30353b, roughness: 0.35, metalness: 0.8 }),
    audio: std({ color: 0xc9a43a, roughness: 0.35, metalness: 0.7 }),
    gold: std({ color: 0xd6a756, roughness: 0.3, metalness: 1 }),
    chip: std({ color: 0x111417, roughness: 0.45, metalness: 0.3 }),
    blade: std({ color: 0x1d2228, roughness: 0.5, metalness: 0.2, side: THREE.DoubleSide }),
    rgb: std({ color: VERT, emissive: VERT, emissiveIntensity: 1.15, roughness: 0.3 }),
    usb: std({ color: 0x2563eb, roughness: 0.5 }),
  };

  const board = new THREE.Group();
  scene.add(board);
  const add = (geo, m, x, y, z, parent = board) => {
    const o = new THREE.Mesh(geo, m);
    o.position.set(x, y, z);
    o.castShadow = true;
    o.receiveShadow = true;
    parent.add(o);
    return o;
  };
  const rb = (w, h, d, r = 0.02) => new RoundedBoxGeometry(w, h, d, 2, Math.min(r, w / 2.1, h / 2.1, d / 2.1));
  const instances = (geo, m, pts, parent = board) => {
    const im = new THREE.InstancedMesh(geo, m, pts.length);
    const m4 = new THREE.Matrix4();
    pts.forEach(([x, y, z], i) => im.setMatrixAt(i, m4.makeTranslation(x, y, z)));
    im.castShadow = true;
    im.receiveShadow = true;
    parent.add(im);
    return im;
  };
  const texture = (w, h, draw) => {
    const c = document.createElement('canvas');
    c.width = w; c.height = h;
    draw(c.getContext('2d'), w, h);
    const t = new THREE.CanvasTexture(c);
    t.colorSpace = THREE.SRGBColorSpace;
    t.anisotropy = aniso;
    return t;
  };
  // Décalcomanie posée à plat (sérigraphie, gravure) sur une face horizontale.
  const decal = (w, d, draw, x, y, z, rotY = 0, parent = board, px = 512) => {
    const t = texture(px, Math.round((px * d) / w), draw);
    const m = new THREE.Mesh(new THREE.PlaneGeometry(w, d),
      std({ map: t, transparent: true, roughness: 0.55, metalness: 0.3, polygonOffset: true, polygonOffsetFactor: -2 }));
    m.rotation.set(-Math.PI / 2, 0, rotY);
    m.position.set(x, y, z);
    m.receiveShadow = true;
    parent.add(m);
    return m;
  };
  const FONT = "'Segoe UI', Arial, sans-serif";
  const ecrire = (txt, size, color = 'rgba(214,221,226,.85)', weight = 700, spacing = 0) => (g, w, h) => {
    g.fillStyle = color;
    g.font = `${weight} ${size}px ${FONT}`;
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    if ('letterSpacing' in g) g.letterSpacing = `${spacing}px`;
    txt.split('\n').forEach((l, i, a) => g.fillText(l, w / 2, h / 2 + (i - (a.length - 1) / 2) * size * 1.15));
  };

  // ── Pistes de données (dessinées dans la sérigraphie et parcourues par les impulsions) ──
  const routes = [
    [[-0.21, -1.45], [0.3, -1.45]],
    [[-0.21, -0.92], [0.3, -0.92], [0.3, 0.16], [1.33, 0.16], [1.33, -1.95], [2.35, -1.95]],
    [[0.3, 0.16], [0.3, 0.36], [-0.4, 0.36]],
    [[1.55, 0.95], [1.55, 0.62], [2.72, 0.62]],
    [[0.82, 1.62], [0.56, 1.62], [0.56, 2.3], [-0.35, 2.3], [-0.35, 2.12]],
    [[0.82, 1.38], [-0.38, 1.38], [-0.38, 1.5]],
    [[2.42, -0.15], [2.42, 0.32], [1.75, 0.32]],
    [[-1.2, -0.62], [-1.42, -0.4], [-2.12, -0.4], [-2.12, 0.3]],
  ];

  // ── PCB : plaque + texture (masque noir, pistes, vias, sérigraphie, trous de fixation) ──
  add(rb(W, 0.1, D, 0.03), mat.pcbSide, 0, 0, 0);
  const holes = [[-2.8, -2.2], [2.65, -2.2], [-2.8, 0.32], [0.22, 0.38], [2.65, 0.32], [-2.8, 2.25], [0.22, 2.25], [2.65, 2.25]];
  const pcbTex = texture(2048, Math.round((2048 * D) / W), (g, cw, ch) => {
    const S = cw / W, X = (x) => (x + W / 2) * S, Z = (z) => (z + D / 2) * S;
    const r = rng(7);
    const grad = g.createLinearGradient(0, 0, cw, ch);
    grad.addColorStop(0, '#111816'); grad.addColorStop(1, '#0c110f');
    g.fillStyle = grad; g.fillRect(0, 0, cw, ch);
    // Bus de pistes discrets (routage orthogonal + 45°)
    g.lineCap = 'round'; g.lineJoin = 'round';
    for (let i = 0; i < 190; i++) {
      let x = r() * W - W / 2, z = r() * D - D / 2;
      const n = 2 + Math.floor(r() * 5), horiz = r() < 0.5, s = r() < 0.5 ? 1 : -1;
      const l1 = 0.15 + r() * 0.8, l2 = 0.05 + r() * 0.25, l3 = 0.1 + r() * 0.6;
      g.strokeStyle = `rgba(${38 + r() * 14},${66 + r() * 20},${56 + r() * 12},${0.45 + r() * 0.3})`;
      g.lineWidth = 1.6 + r() * 1.4;
      for (let k = 0; k < n; k++) {
        const o = k * 0.028;
        const pts = horiz
          ? [[x, z + o], [x + l1, z + o], [x + l1 + l2, z + o + s * l2], [x + l1 + l2 + l3, z + o + s * l2]]
          : [[x + o, z], [x + o, z + l1], [x + o + s * l2, z + l1 + l2], [x + o + s * l2, z + l1 + l2 + l3]];
        g.beginPath();
        pts.forEach(([a, b], j) => (j ? g.lineTo(X(a), Z(b)) : g.moveTo(X(a), Z(b))));
        g.stroke();
      }
    }
    // Vias
    for (let i = 0; i < 520; i++) {
      const x = X(r() * W - W / 2), y = Z(r() * D - D / 2);
      g.fillStyle = '#3c4a44'; g.beginPath(); g.arc(x, y, 3.2, 0, 7); g.fill();
      g.fillStyle = '#0b0f0e'; g.beginPath(); g.arc(x, y, 1.3, 0, 7); g.fill();
    }
    // Pistes principales (bus de 3) — parcourues par les impulsions
    for (const pts of routes) {
      for (const [off, col, lw] of [[-0.035, '#1f4a3a', 3], [0.035, '#1f4a3a', 3], [0, '#2f7a5c', 5]]) {
        g.strokeStyle = col; g.lineWidth = lw; g.beginPath();
        pts.forEach(([a, b], j) => {
          const [na, nb] = pts[Math.min(j + 1, pts.length - 1)], [pa, pb] = pts[Math.max(j - 1, 0)];
          const dx = Math.sign(j < pts.length - 1 ? na - a : a - pa), dz = Math.sign(j < pts.length - 1 ? nb - b : b - pb);
          const px = X(a + -dz * off), py = Z(b + dx * off);
          j ? g.lineTo(px, py) : g.moveTo(px, py);
        });
        g.stroke();
      }
      for (const [a, b] of [pts[0], pts[pts.length - 1]]) {
        g.fillStyle = '#3b8f6c'; g.beginPath(); g.arc(X(a), Z(b), 7, 0, 7); g.fill();
      }
    }
    // Contours sérigraphiés des composants
    g.strokeStyle = 'rgba(214,221,226,.32)'; g.lineWidth = 2.5;
    const cadre = (x0, z0, x1, z1) => g.strokeRect(X(x0), Z(z0), X(x1) - X(x0), Z(z1) - Z(z0));
    cadre(-1.24, -1.75, -0.16, -0.65);
    [0.45, 0.65, 0.95, 1.15].forEach((x) => cadre(x - 0.08, -2.36, x + 0.08, 0.06));
    cadre(-2.35, 0.47, -0.45, 0.63); cadre(-2.35, 1.94, -0.45, 2.1);
    cadre(2.62, -1.31, 2.94, -0.19); cadre(0.78, 0.93, 2.32, 2.17);
    // Ligne d'isolation de la zone audio
    g.strokeStyle = 'rgba(120,200,170,.35)'; g.setLineDash([10, 8]); g.lineWidth = 3;
    g.beginPath(); g.moveTo(X(-2.38), Z(1.38)); g.lineTo(X(-2.38), Z(2.44)); g.stroke(); g.setLineDash([]);
    // Textes sérigraphiés
    const txt = (s, x, z, size, rot = 0, a = 0.72, w = 700) => {
      g.save(); g.translate(X(x), Z(z)); g.rotate(rot);
      g.fillStyle = `rgba(214,221,226,${a})`; g.font = `${w} ${size}px ${FONT}`;
      g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(s, 0, 0); g.restore();
    };
    ['DDR5_A1', 'DDR5_A2', 'DDR5_B1', 'DDR5_B2'].forEach((s, i) => txt(s, [0.45, 0.65, 0.95, 1.15][i], 0.25, 15, -Math.PI / 2));
    txt('TS-X1 NEXUS', 1.92, -1.05, 46, -Math.PI / 2, 0.85, 800);
    txt('GAMING · ATX · DDR5', 2.2, -1.05, 20, -Math.PI / 2, 0.55, 600);
    txt('ATX_PWR', 2.5, -0.75, 18, -Math.PI / 2);
    txt('CPU_FAN', 1.62, -2.18, 16); txt('SYS_FAN1', 2.12, -2.18, 16); txt('ARGB', 2.58, -2.18, 16);
    txt('SATA6G_1-4', 2.58, 0.9, 16, -Math.PI / 2);
    txt('PCIEX16_2', -0.05, 2.02, 16); txt('M.2_2', -0.25, 1.62, 16);
    txt('BAT', 0.3, 1.33, 14); txt('AUDIO', -2.7, 1.42, 16);
    txt('EPS_12V', -2.0, -2.12, 14);
    txt('F_PANEL', 2.5, 2.16, 15); txt('USB3_1', 1.85, 2.16, 15);
    txt('LGA-TS1', -0.7, -0.56, 16);
    txt('TECHSTORE', -0.4, 2.40, 18, 0, 0.6, 800);
    // Trous de fixation (anneau métallisé)
    for (const [a, b] of holes) {
      g.fillStyle = '#8f9aa3'; g.beginPath(); g.arc(X(a), Z(b), 0.105 * S, 0, 7); g.fill();
      g.fillStyle = '#050706'; g.beginPath(); g.arc(X(a), Z(b), 0.06 * S, 0, 7); g.fill();
    }
    g.strokeStyle = 'rgba(214,221,226,.18)'; g.lineWidth = 6; g.strokeRect(10, 10, cw - 20, ch - 20);
  });
  const top = new THREE.Mesh(new THREE.PlaneGeometry(W - 0.03, D - 0.03),
    std({ map: pcbTex, roughness: 0.58, metalness: 0.25 }));
  top.rotation.x = -Math.PI / 2;
  top.position.y = TOP + 0.001;
  top.receiveShadow = true;
  board.add(top);
  instances(new THREE.TorusGeometry(0.075, 0.018, 8, 24).rotateX(Math.PI / 2), mat.nickel,
    holes.map(([x, z]) => [x, TOP + 0.01, z]));

  // ── Panneau arrière (cache E/S) + ports ──
  add(rb(0.74, 0.55, 1.8, 0.06), mat.shroud, -2.67, TOP + 0.275, -1.52);
  add(rb(0.03, 0.035, 1.55, 0.01), mat.rgb, -2.305, TOP + 0.5, -1.52);
  decal(0.6, 1.6, (g, w, h) => {
    g.strokeStyle = 'rgba(255,255,255,.06)'; g.lineWidth = 3;
    for (let i = -h; i < w + h; i += 22) { g.beginPath(); g.moveTo(i, 0); g.lineTo(i + h * 0.4, h); g.stroke(); }
    g.save(); g.translate(w / 2, h / 2); g.rotate(-Math.PI / 2);
    ecrire('TECHSTORE\nNEXUS', 62, 'rgba(206,214,220,.8)', 800, 6)(g, 0, 0); g.restore();
  }, -2.67, TOP + 0.552, -1.52);
  const ports = [[-2.3, 0.14, 0.15, mat.alu], [-2.06, 0.14, 0.15, mat.usb], [-1.82, 0.12, 0.17, mat.alu],
    [-1.55, 0.16, 0.16, mat.alu2], [-1.3, 0.14, 0.15, mat.usb], [-1.06, 0.12, 0.12, mat.alu], [-0.85, 0.12, 0.12, mat.alu]];
  ports.forEach(([z, h, d, m]) => add(rb(0.12, h, d, 0.015), m, -3.08, TOP + 0.12, z));

  // ── Alimentation CPU : EPS 8 broches, VRM à ailettes, caloduc, selfs, condensateurs ──
  add(rb(0.42, 0.2, 0.2, 0.02), mat.plastic, -2.0, TOP + 0.1, -2.3);
  add(rb(1.95, 0.2, 0.4, 0.04), mat.gunmetal, -0.78, TOP + 0.1, -2.05);
  instances(new THREE.BoxGeometry(0.035, 0.12, 0.36), mat.gunmetal,
    Array.from({ length: 24 }, (_, i) => [-1.72 + i * 0.08, TOP + 0.26, -2.05]));
  add(rb(1.9, 0.025, 0.03, 0.01), mat.alu, -0.78, TOP + 0.19, -1.85);
  add(rb(0.4, 0.22, 1.35, 0.04), mat.gunmetal, -1.98, TOP + 0.11, -1.2);
  instances(new THREE.BoxGeometry(0.36, 0.12, 0.035), mat.gunmetal,
    Array.from({ length: 16 }, (_, i) => [-1.98, TOP + 0.28, -1.82 + i * 0.083]));
  const pipe = new THREE.CatmullRomCurve3([
    new THREE.Vector3(-1.98, TOP + 0.36, -0.62), new THREE.Vector3(-1.98, TOP + 0.37, -1.75),
    new THREE.Vector3(-1.8, TOP + 0.37, -2.02), new THREE.Vector3(-0.2, TOP + 0.36, -2.05)]);
  add(new THREE.TubeGeometry(pipe, 48, 0.035, 12), mat.nickel, 0, 0, 0);
  const chokes = [];
  for (let i = 0; i < 9; i++) chokes.push([-1.55 + i * 0.2, TOP + 0.06, -1.78]);
  for (let i = 0; i < 5; i++) chokes.push([-1.62, TOP + 0.06, -1.5 + i * 0.2]);
  instances(rb(0.15, 0.12, 0.15, 0.02), mat.choke, chokes);
  const caps = [];
  for (let i = 0; i < 5; i++) caps.push([-1.4, TOP + 0.065, -1.5 + i * 0.2]);
  for (let i = 0; i < 6; i++) caps.push([1.5 + (i % 3) * 0.13, TOP + 0.065, -1.95 + Math.floor(i / 3) * 0.13]);
  for (let i = 0; i < 4; i++) caps.push([2.35, TOP + 0.065, 1.55 + i * 0.13]);
  instances(new THREE.CylinderGeometry(0.045, 0.045, 0.13, 16), mat.cap, caps);

  // ── Socket + processeur ──
  const SC = { x: -0.7, z: -1.2 };
  add(rb(0.98, 0.05, 1.0, 0.015), mat.plastic, SC.x, TOP + 0.025, SC.z);
  for (const [w, d, x, z] of [[0.92, 0.06, 0, -0.43], [0.92, 0.06, 0, 0.43], [0.06, 0.86, -0.43, 0], [0.06, 0.86, 0.43, 0]])
    add(rb(w, 0.035, d, 0.012), mat.alu, SC.x + x, TOP + 0.065, SC.z + z);
  add(new THREE.CylinderGeometry(0.018, 0.018, 0.95, 12).rotateX(Math.PI / 2), mat.alu, SC.x + 0.53, TOP + 0.07, SC.z);
  add(rb(0.12, 0.03, 0.04, 0.01), mat.alu, SC.x + 0.47, TOP + 0.07, SC.z + 0.47);
  add(rb(0.64, 0.07, 0.64, 0.035), mat.nickel, SC.x, TOP + 0.1, SC.z);
  decal(0.54, 0.54, ecrire('TECHSTORE\nTS CORE X9\n24C · 5.8 GHz', 46, 'rgba(70,78,86,.75)', 700), SC.x, TOP + 0.137, SC.z);
  const cpuRing = add(new THREE.TorusGeometry(0.47, 0.016, 12, 64).rotateX(Math.PI / 2), mat.rgb, SC.x, TOP + 0.1, SC.z);
  cpuRing.castShadow = false;
  const glow = new THREE.PointLight(VERT, 7, 5, 1.6);
  glow.position.set(SC.x, 1.1, SC.z);
  board.add(glow);

  // ── Mémoire DDR5 : 4 slots + barrettes à dissipateur et barre RGB ──
  const ramLeds = [];
  [0.45, 0.65, 0.95, 1.15].forEach((x, i) => {
    add(rb(0.11, 0.1, 2.36, 0.015), i % 2 ? mat.plastic : mat.plastic2, x, TOP + 0.05, -1.15);
    add(rb(0.13, 0.12, 0.08, 0.015), mat.plastic2, x, TOP + 0.08, -2.36);
    add(rb(0.13, 0.12, 0.08, 0.015), mat.plastic2, x, TOP + 0.08, 0.06);
    add(rb(0.07, 0.52, 2.2, 0.02), mat.gunmetal, x, TOP + 0.36, -1.15);
    add(rb(0.075, 0.05, 2.2, 0.015), mat.alu2, x, TOP + 0.6, -1.15);
    const led = std({ color: VERT, emissive: VERT, emissiveIntensity: 0.9, roughness: 0.3, transparent: true, opacity: 0.95 });
    add(rb(0.06, 0.07, 2.1, 0.02), led, x, TOP + 0.66, -1.15).castShadow = false;
    ramLeds.push(led);
  });

  // ── Connecteurs : ATX 24 broches, en-têtes, SATA, façade ──
  add(rb(0.26, 0.24, 1.05, 0.02), mat.plastic, 2.78, TOP + 0.12, -0.75);
  decal(0.2, 0.98, (g, w, h) => {
    g.fillStyle = '#050607';
    for (let r = 0; r < 12; r++) for (let c = 0; c < 2; c++) g.fillRect(14 + c * (w / 2), 10 + r * (h / 12), w / 2 - 28, h / 12 - 18);
  }, 2.78, TOP + 0.242, -0.75, 0, board, 128);
  [[1.62, -2.33], [2.12, -2.33]].forEach(([x, z]) => add(rb(0.2, 0.1, 0.09, 0.01), mat.white, x, TOP + 0.05, z));
  add(rb(0.26, 0.1, 0.09, 0.01), mat.plastic2, 2.58, TOP + 0.05, -2.33);
  [0.5, 0.74, 0.98, 1.22].forEach((z) => add(rb(0.17, 0.14, 0.2, 0.015), mat.plastic, 2.86, TOP + 0.07, z));
  [[1.85, 2.33, 0.5], [2.5, 2.33, 0.36]].forEach(([x, z, w]) => {
    add(rb(w, 0.08, 0.12, 0.01), mat.plastic, x, TOP + 0.04, z);
    instances(new THREE.BoxGeometry(0.018, 0.08, 0.018), mat.gold,
      Array.from({ length: Math.round(w / 0.06) * 2 }, (_, i) => [x - w / 2 + 0.04 + Math.floor(i / 2) * 0.06, TOP + 0.11, z - 0.025 + (i % 2) * 0.05]));
  });
  [[2.18, -0.05], [2.18, 0.05], [2.28, -0.05], [2.28, 0.05]].forEach(([x, z], i) => {
    const m = i === 0 ? mat.rgb : mat.plastic2;
    add(rb(0.05, 0.03, 0.05, 0.01), m, x, TOP + 0.015, z);
  });
  [[1.9, -1.45, 0.34], [1.85, -0.55, 0.26], [2.05, 1.45, 0.3]].forEach(([x, z, s]) => add(rb(s, 0.03, s, 0.01), mat.chip, x, TOP + 0.015, z));

  // ── Stockage et extensions : M.2, PCIe, pile CMOS ──
  const m2 = (x, z, w) => {
    add(rb(w, 0.07, 0.34, 0.025), mat.shroud, x, TOP + 0.035, z);
    add(rb(w - 0.1, 0.012, 0.02, 0.005), mat.rgb, x, TOP + 0.075, z - 0.12).castShadow = false;
    decal(w - 0.2, 0.18, ecrire('M.2 · GEN5 · HEATSINK', 30, 'rgba(190,200,208,.65)', 700, 4), x, TOP + 0.072, z + 0.04, 0, board, 512);
  };
  m2(-0.85, -0.2, 1.7);
  m2(-1.3, 1.62, 1.6);
  add(rb(1.8, 0.13, 0.14, 0.02), mat.alu, -1.4, TOP + 0.065, 0.55);
  add(rb(1.8, 0.11, 0.12, 0.02), mat.plastic, -1.4, TOP + 0.055, 2.02);
  add(rb(0.08, 0.13, 0.16, 0.01), mat.plastic2, -0.46, TOP + 0.07, 2.02);
  add(new THREE.CylinderGeometry(0.17, 0.17, 0.05, 32), mat.nickel, 0.3, TOP + 0.03, 1.62);
  add(new THREE.CylinderGeometry(0.19, 0.19, 0.02, 32), mat.plastic, 0.3, TOP + 0.01, 1.62);

  // ── Chipset ──
  add(rb(1.45, 0.12, 1.15, 0.05), mat.shroud, 1.55, TOP + 0.06, 1.55);
  add(rb(1.2, 0.015, 0.025, 0.006), mat.rgb, 1.55, TOP + 0.125, 1.08).castShadow = false;
  decal(1.3, 0.95, (g, w, h) => {
    g.strokeStyle = 'rgba(255,255,255,.07)'; g.lineWidth = 4;
    for (let i = 0; i < 9; i++) { g.beginPath(); g.moveTo(w * 0.55 + i * 18, 0); g.lineTo(w * 0.25 + i * 18, h); g.stroke(); }
    ecrire('TS-X1\nCHIPSET', 64, 'rgba(206,214,220,.85)', 800, 6)(g, w * 0.82, h);
  }, 1.55, TOP + 0.122, 1.58);

  // ── Zone audio ──
  instances(new THREE.CylinderGeometry(0.06, 0.06, 0.16, 18), mat.audio,
    [[-2.85, 0, 1.7], [-2.68, 0, 1.7], [-2.85, 0, 1.9], [-2.68, 0, 1.9], [-2.85, 0, 2.1], [-2.68, 0, 2.1]].map(([x, , z]) => [x, TOP + 0.08, z]));
  add(rb(0.34, 0.05, 0.34, 0.01), mat.alu2, -2.55, TOP + 0.025, 2.32);

  // ── Carte graphique (triple ventilateur), enfichée dans le PCIe x16 n° 1 ──
  const L = 5.0, H = 1.38, T = 0.72;
  const gpu = new THREE.Group();
  gpu.position.set(-2.98 + L / 2, TOP + 0.12 + H / 2, 0.52 + T / 2);
  board.add(gpu);
  add(rb(L, H, 0.035, 0.03), mat.gunmetal, 0, 0, -T / 2 + 0.018, gpu);
  add(rb(L - 0.1, H - 0.1, 0.12, 0.02), mat.chip, 0, 0, -0.24, gpu);
  add(rb(L, 0.05, T, 0.02), mat.shroud, 0, H / 2 - 0.025, 0, gpu);
  add(rb(L, 0.05, T, 0.02), mat.shroud, 0, -H / 2 + 0.025, 0, gpu);
  add(rb(0.05, H, T, 0.02), mat.shroud, L / 2 - 0.025, 0, 0, gpu);
  instances(new THREE.BoxGeometry(0.012, H - 0.12, 0.4), mat.alu,
    Array.from({ length: Math.floor((L - 0.2) / 0.045) }, (_, i) => [-L / 2 + 0.1 + i * 0.045, 0, 0.03]), gpu);
  const fx = [-1.62, 0, 1.62];
  const plaque = new THREE.Shape();
  const rr = 0.12;
  plaque.moveTo(-L / 2 + rr, -H / 2); plaque.lineTo(L / 2 - rr, -H / 2); plaque.quadraticCurveTo(L / 2, -H / 2, L / 2, -H / 2 + rr);
  plaque.lineTo(L / 2, H / 2 - rr); plaque.quadraticCurveTo(L / 2, H / 2, L / 2 - rr, H / 2);
  plaque.lineTo(-L / 2 + rr, H / 2); plaque.quadraticCurveTo(-L / 2, H / 2, -L / 2, H / 2 - rr);
  plaque.lineTo(-L / 2, -H / 2 + rr); plaque.quadraticCurveTo(-L / 2, -H / 2, -L / 2 + rr, -H / 2);
  fx.forEach((x) => { const p = new THREE.Path(); p.absarc(x, 0, 0.6, 0, Math.PI * 2, true); plaque.holes.push(p); });
  add(new THREE.ExtrudeGeometry(plaque, { depth: 0.05, bevelEnabled: true, bevelSize: 0.015, bevelThickness: 0.015, bevelSegments: 2, curveSegments: 48 }),
    mat.shroud, 0, 0, T / 2 - 0.06, gpu);
  [-0.81, 0.81].forEach((x) => {
    [-1, 1].forEach((s) => {
      const a = add(rb(0.34, 0.03, 0.02, 0.008), mat.rgb, x, s * 0.42, T / 2 + 0.01, gpu);
      a.rotation.z = s * 0.75; a.castShadow = false;
    });
  });
  const fans = [];
  const bladeGeo = new THREE.BoxGeometry(0.42, 0.17, 0.01).translate(0.31, 0, 0);
  fx.forEach((x) => {
    const fan = new THREE.Group();
    fan.position.set(x, 0, T / 2 - 0.09);
    for (let b = 0; b < 11; b++) {
      const pivot = new THREE.Group();
      pivot.rotation.z = (b / 11) * Math.PI * 2;
      const blade = new THREE.Mesh(bladeGeo, mat.blade);
      blade.rotation.x = 0.5;
      blade.castShadow = true;
      pivot.add(blade);
      fan.add(pivot);
    }
    const hub = add(new THREE.CylinderGeometry(0.15, 0.15, 0.07, 32).rotateX(Math.PI / 2), mat.gunmetal, 0, 0, 0.01, fan);
    hub.castShadow = false;
    decal(0.22, 0.22, ecrire('TS', 120, 'rgba(46,229,157,.95)', 800), 0, 0, 0.047, 0, fan, 256).rotation.set(0, 0, 0);
    gpu.add(fan);
    fans.push(fan);
    const ring = add(new THREE.TorusGeometry(0.6, 0.018, 10, 64), mat.rgb, x, 0, T / 2 - 0.005, gpu);
    ring.castShadow = false;
  });
  add(rb(L * 0.72, 0.03, 0.035, 0.012), mat.rgb, 0.2, H / 2 + 0.01, T / 2 - 0.03, gpu).castShadow = false;
  decal(L * 0.5, T * 0.55, ecrire('TECHSTORE  ·  TS FORGE 9', 54, 'rgba(206,214,220,.82)', 800, 10), -0.4, H / 2 + 0.002, -0.04, 0, gpu, 1024);
  add(rb(0.34, 0.12, 0.16, 0.015), mat.plastic, 1.45, H / 2 + 0.06, -0.12, gpu);
  add(rb(0.03, H + 0.15, T + 0.04, 0.006), mat.alu, -L / 2 - 0.015, -0.03, 0, gpu);
  [-0.45, -0.15, 0.15, 0.45].forEach((y) => add(rb(0.06, 0.12, 0.2, 0.01), mat.alu2, -L / 2 - 0.05, y, 0.05, gpu));
  add(new THREE.BoxGeometry(1.6, 0.1, 0.03), mat.gold, -0.92, -H / 2 - 0.05, -0.26, gpu);

  // ── Impulsions de données ──
  const pulses = [];
  const pulseGeo = new THREE.SphereGeometry(0.038, 12, 12);
  for (const pts of routes) {
    const v = pts.map(([x, z]) => new THREE.Vector3(x, TOP + 0.012, z));
    const curve = new THREE.CurvePath();
    for (let i = 0; i < v.length - 1; i++) curve.add(new THREE.LineCurve3(v[i], v[i + 1]));
    const n = curve.getLength() > 2 ? 3 : 2;
    for (let k = 0; k < n; k++) {
      const p = new THREE.Mesh(pulseGeo, mat.rgb);
      board.add(p);
      pulses.push({ mesh: p, curve, offset: k / n + Math.random() * 0.2, speed: 0.6 / curve.getLength() * (0.8 + Math.random() * 0.4) });
    }
  }

  // ── Poussière lumineuse ──
  const N = 160;
  const pos = new Float32Array(N * 3);
  for (let i = 0; i < N; i++) {
    pos[i * 3] = (Math.random() - 0.5) * 11;
    pos[i * 3 + 1] = Math.random() * 4 - 0.5;
    pos[i * 3 + 2] = (Math.random() - 0.5) * 9;
  }
  const dustGeo = new THREE.BufferGeometry();
  dustGeo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  const dust = new THREE.Points(dustGeo, new THREE.PointsMaterial({ color: VERT, size: 0.035, transparent: true, opacity: 0.55, depthWrite: false }));
  scene.add(dust);

  board.rotation.set(0.05, -0.55, 0);

  // ── Taille / visibilité ──
  const fit = () => {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    renderer.setPixelRatio(Math.min(devicePixelRatio || 1, 1.5) * (innerWidth < 760 ? 0.85 : 1));
    renderer.setSize(w, h, false);
    cam.aspect = w / h;
    cam.position.copy(visee).addScaledVector(axe, 11.2 * Math.max(1, 1.3 / (w / h)));
    cam.lookAt(visee);
    cam.updateProjectionMatrix();
    renderer.render(scene, cam);
  };
  new ResizeObserver(fit).observe(canvas);
  fit();

  let visible = true, paused = reduce;
  new IntersectionObserver(([e]) => { visible = e.isIntersecting; }).observe(box);

  // Parallaxe souris
  const target = { x: 0, y: 0 };
  box.addEventListener('pointermove', (e) => {
    const r = box.getBoundingClientRect();
    target.x = ((e.clientX - r.left) / r.width - 0.5) * 2;
    target.y = ((e.clientY - r.top) / r.height - 0.5) * 2;
  });
  box.addEventListener('pointerleave', () => { target.x = 0; target.y = 0; });

  // Bouton pause (WCAG 2.2.2 — mouvement > 5 s)
  const btn = document.getElementById('scene-pause');
  if (btn && !reduce) {
    btn.hidden = false;
    btn.addEventListener('click', () => {
      paused = !paused;
      btn.setAttribute('aria-pressed', String(paused));
      btn.setAttribute('aria-label', paused ? "Reprendre l'animation" : "Mettre l'animation en pause");
      btn.innerHTML = `<i data-lucide="${paused ? 'play' : 'pause'}"></i>`;
      window.lucide?.createIcons();
    });
  }

  let t = 0, avant = 0;
  const pose = (time) => {
    board.rotation.y = -0.55 + Math.sin(time * 0.25) * 0.18 + target.x * 0.18;
    board.rotation.x = 0.05 + target.y * 0.08;
    board.position.y = Math.sin(time * 0.8) * 0.06;
    fans.forEach((f, i) => (f.rotation.z = -time * (4 + i)));
    ramLeds.forEach((m, i) => (m.emissiveIntensity = 0.85 + Math.sin(time * 2 + i) * 0.35));
    cpuRing.scale.setScalar(1 + Math.sin(time * 2.2) * 0.04);
    glow.intensity = 7 + Math.sin(time * 1.6) * 2;
    for (const p of pulses) {
      const u = (p.offset + time * p.speed) % 1;
      p.mesh.position.copy(p.curve.getPointAt(u));
    }
    dust.rotation.y = time * 0.02;
  };

  pose(1.2);
  renderer.render(scene, cam);

  renderer.setAnimationLoop((ms) => {
    const dt = avant ? Math.min((ms - avant) / 1000, 0.05) : 0;
    avant = ms;
    if (paused || !visible || document.hidden) return;
    t += dt;
    pose(t + 1.2);
    renderer.render(scene, cam);
  });
}

// Environnement « studio » généré (reflets des métaux) : aucune image HDRI téléchargée.
function studio(renderer) {
  const pm = new THREE.PMREMGenerator(renderer);
  const env = new THREE.Scene();
  env.add(new THREE.Mesh(new THREE.BoxGeometry(20, 12, 20), new THREE.MeshBasicMaterial({ color: 0x0b1116, side: THREE.BackSide })));
  const panneau = (w, h, color, k, x, y, z) => {
    const m = new THREE.Mesh(new THREE.PlaneGeometry(w, h),
      new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(k), side: THREE.DoubleSide }));
    m.position.set(x, y, z);
    m.lookAt(0, 0, 0);
    env.add(m);
  };
  panneau(9, 3, 0xffffff, 3.2, 0, 5.5, 2);
  panneau(3, 6, 0x2ee59d, 2.2, -9, 2, -3);
  panneau(3, 6, 0x60a5fa, 1.8, 9, 2, -2);
  panneau(7, 2, 0xffffff, 1.2, 0, 2, 9);
  const tex = pm.fromScene(env, 0.04).texture;
  pm.dispose();
  return tex;
}

const box = document.getElementById('hero-visual');
if (box) {
  try { init(box); } catch (err) { console.warn('Scène 3D désactivée :', err); }
}
