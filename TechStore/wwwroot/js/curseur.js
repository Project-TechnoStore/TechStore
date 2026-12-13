// Curseur TechStore : point + anneau à inertie, traînée « piste de circuit », projecteur sur la grille,
// étincelles au clic, boutons aimantés. Ordinateurs uniquement (souris), coupé si « réduire les animations ».
(() => {
  'use strict';
  const souris = matchMedia('(hover: hover) and (pointer: fine)');
  const reduit = matchMedia('(prefers-reduced-motion: reduce)');
  if (!souris.matches || reduit.matches) return;

  const root = document.documentElement;
  root.classList.add('curseur-actif');

  const point = document.createElement('div'); point.className = 'cur-point';
  const anneau = document.createElement('div'); anneau.className = 'cur-anneau';
  const spot = document.createElement('div'); spot.className = 'cur-spot';
  const toile = document.createElement('canvas'); toile.className = 'cur-toile';
  [spot, toile, anneau, point].forEach((el) => { el.setAttribute('aria-hidden', 'true'); document.body.appendChild(el); });
  const ctx = toile.getContext('2d');

  const DPR = Math.min(devicePixelRatio || 1, 1.5);
  const dimensionner = () => {
    toile.width = Math.round(innerWidth * DPR); toile.height = Math.round(innerHeight * DPR);
    ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
  };
  dimensionner(); addEventListener('resize', dimensionner);

  const INTERACTIF = 'a, button, [role="button"], label, select, summary, .product, .chip, .test-card';
  const SAISIE = 'input:not([type="checkbox"]):not([type="radio"]):not([type="submit"]):not([type="button"]), textarea, [contenteditable="true"]';

  let mx = innerWidth / 2, my = innerHeight / 2, ax = mx, ay = my, visible = false, survol = false, presse = false, saisie = false;
  let trace = [];          // points de la traînée {x, y, t}
  let etincelles = [];     // particules du clic
  let anim = 0, dernier = performance.now();

  // Traînée « circuit » : on ne garde que des segments horizontaux, verticaux ou à 45°.
  const ajouterPoint = (x, y) => {
    const prec = trace[trace.length - 1];
    if (prec) {
      const dx = x - prec.x, dy = y - prec.y, d = Math.hypot(dx, dy);
      if (d < 7) return;
      const angle = Math.round(Math.atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
      x = prec.x + Math.cos(angle) * d; y = prec.y + Math.sin(angle) * d;
    }
    trace.push({ x, y, t: performance.now() });
    if (trace.length > 40) trace.shift();
  };

  const demarrer = () => { if (!anim) { dernier = performance.now(); anim = requestAnimationFrame(boucle); } };

  addEventListener('pointermove', (e) => {
    if (e.pointerType !== 'mouse') return;
    mx = e.clientX; my = e.clientY;
    if (!visible) { visible = true; ax = mx; ay = my; root.classList.add('curseur-visible'); }
    point.style.transform = `translate3d(${mx}px, ${my}px, 0)`;
    root.style.setProperty('--cur-x', mx + 'px'); root.style.setProperty('--cur-y', my + 'px');
    const cible = e.target instanceof Element ? e.target : null;
    saisie = !!cible?.closest(SAISIE);
    survol = !saisie && !!cible?.closest(INTERACTIF);
    root.classList.toggle('curseur-saisie', saisie);
    anneau.classList.toggle('survol', survol);
    if (!saisie) ajouterPoint(mx, my);
    demarrer();
  }, { passive: true });

  document.addEventListener('pointerleave', () => { visible = false; root.classList.remove('curseur-visible'); });
  addEventListener('pointerdown', (e) => {
    if (e.pointerType !== 'mouse') return;
    presse = true; anneau.classList.add('presse');
    if (saisie) return;
    // Gerbe d'étincelles vert → bleu.
    for (let i = 0; i < 14; i++) {
      const a = (Math.PI * 2 * i) / 14 + Math.random() * 0.4, v = 2.2 + Math.random() * 3.2;
      etincelles.push({ x: e.clientX, y: e.clientY, vx: Math.cos(a) * v, vy: Math.sin(a) * v, vie: 1, teinte: 150 + Math.random() * 65 });
    }
    demarrer();
  });
  addEventListener('pointerup', () => { presse = false; anneau.classList.remove('presse'); });

  function boucle(t) {
    const dt = Math.min(48, t - dernier) / 16.67; dernier = t;
    // Anneau avec inertie (ressort amorti).
    ax += (mx - ax) * Math.min(1, 0.2 * dt); ay += (my - ay) * Math.min(1, 0.2 * dt);
    anneau.style.transform = `translate3d(${ax}px, ${ay}px, 0)`;

    ctx.clearRect(0, 0, innerWidth, innerHeight);
    const maintenant = performance.now();
    trace = trace.filter((p) => maintenant - p.t < 420);
    if (trace.length > 1) {
      ctx.lineCap = 'round'; ctx.lineJoin = 'round';
      for (let i = 1; i < trace.length; i++) {
        const p0 = trace[i - 1], p1 = trace[i], vie = 1 - (maintenant - p1.t) / 420, k = i / trace.length;
        ctx.strokeStyle = `hsla(${155 + 60 * (1 - k)}, 85%, 62%, ${0.55 * vie})`;
        ctx.lineWidth = 2.4 * vie + 0.4;
        ctx.beginPath(); ctx.moveTo(p0.x, p0.y); ctx.lineTo(p1.x, p1.y); ctx.stroke();
        if (i % 6 === 0) {   // pastilles de soudure le long de la piste
          ctx.fillStyle = `hsla(${155 + 60 * (1 - k)}, 85%, 62%, ${0.7 * vie})`;
          ctx.beginPath(); ctx.arc(p1.x, p1.y, 2.6 * vie + 0.6, 0, Math.PI * 2); ctx.fill();
        }
      }
    }
    etincelles = etincelles.filter((s) => s.vie > 0);
    for (const s of etincelles) {
      s.x += s.vx * dt; s.y += s.vy * dt; s.vx *= 0.92; s.vy = s.vy * 0.92 + 0.08 * dt; s.vie -= 0.035 * dt;
      ctx.fillStyle = `hsla(${s.teinte}, 90%, 65%, ${Math.max(0, s.vie)})`;
      ctx.beginPath(); ctx.arc(s.x, s.y, 2.2 * s.vie + 0.4, 0, Math.PI * 2); ctx.fill();
    }

    const calme = Math.hypot(mx - ax, my - ay) < 0.3 && trace.length < 2 && etincelles.length === 0;
    if (calme || document.hidden) { anim = 0; ctx.clearRect(0, 0, innerWidth, innerHeight); return; }
    anim = requestAnimationFrame(boucle);
  }

  // Boutons aimantés : attirés vers la souris (8 px max), retour en douceur.
  document.querySelectorAll('.btn-primary, .add-btn, .btn-ghost').forEach((b) => {
    b.classList.add('aimant');
    b.addEventListener('pointermove', (e) => {
      if (e.pointerType !== 'mouse') return;
      const r = b.getBoundingClientRect();
      const x = ((e.clientX - r.left) / r.width - 0.5) * 2, y = ((e.clientY - r.top) / r.height - 0.5) * 2;
      b.style.translate = `${(x * 6).toFixed(1)}px ${(y * 5).toFixed(1)}px`;
    });
    b.addEventListener('pointerleave', () => { b.style.translate = ''; });
  });

  const couper = () => { if (reduit.matches || !souris.matches) { root.classList.remove('curseur-actif', 'curseur-visible'); [point, anneau, spot, toile].forEach((el) => el.remove()); cancelAnimationFrame(anim); } };
  reduit.addEventListener?.('change', couper); souris.addEventListener?.('change', couper);
})();
