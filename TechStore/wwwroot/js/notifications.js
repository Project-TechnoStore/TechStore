// ═══ Notifications : cloche du site (visiteur, client, administrateur), temps réel via SignalR ═══
(() => {
  const racine = document.querySelector('[data-notif]');
  if (!racine) return;

  const auth = racine.dataset.auth === '1';
  const btn = racine.querySelector('[data-notif-btn]');
  const panneau = document.getElementById('notif-panel');
  const badge = racine.querySelector('[data-notif-count]');
  const liste = racine.querySelector('[data-notif-liste]');
  const vide = racine.querySelector('[data-notif-vide]');
  const toutLire = racine.querySelector('[data-notif-toutlire]');
  const blocNouv = racine.querySelector('[data-notif-nouv-bloc]');
  const listeNouv = racine.querySelector('[data-notif-nouv]');
  const CLE_VU = 'ts_nouveautes_vu';   // date de la dernière consultation des nouveautés : reste dans le navigateur

  let nonLues = 0;
  let nouveaux = 0;
  let voirNouveautes = !auth;   // un compte peut désactiver les nouveautés dans ses préférences
  const prix = new Intl.NumberFormat('fr-FR', { maximumFractionDigits: 2 });
  const quand = new Intl.RelativeTimeFormat('fr', { numeric: 'auto' });

  const lireVu = () => { try { return parseInt(localStorage.getItem(CLE_VU) || '0', 10) || 0; } catch { return 0; } };
  const ecrireVu = (t) => { try { localStorage.setItem(CLE_VU, String(t)); } catch { /* navigation privée */ } };

  const depuis = (iso) => {
    const s = (new Date(iso).getTime() - Date.now()) / 1000;
    const a = Math.abs(s);
    if (a < 60) return 'à l’instant';
    if (a < 3600) return quand.format(Math.round(s / 60), 'minute');
    if (a < 86400) return quand.format(Math.round(s / 3600), 'hour');
    return quand.format(Math.round(s / 86400), 'day');
  };

  const el = (tag, cls, texte) => { const e = document.createElement(tag); if (cls) e.className = cls; if (texte != null) e.textContent = texte; return e; };
  const icone = (nom) => { const i = document.createElement('i'); i.setAttribute('data-lucide', /^[a-z0-9-]+$/.test(nom) ? nom : 'bell'); return i; };
  const icones = () => window.lucide?.createIcons?.();

  function majBadge() {
    const n = nonLues + (voirNouveautes ? nouveaux : 0);
    badge.hidden = n === 0;
    badge.textContent = n > 99 ? '99+' : String(n);
    btn.setAttribute('aria-label', n === 0 ? 'Notifications' : `Notifications, ${n} nouvelle(s)`);
    if (toutLire) toutLire.hidden = nonLues === 0;
  }

  function ligneNotif(n) {
    const li = el('li', 'ni' + (n.lue ? '' : ' non-lue'));
    li.dataset.id = n.id;
    const a = el('a', 'ni-lien');
    a.href = n.lien;
    const ico = el('span', 'ni-ico'); ico.appendChild(icone(n.icone));
    const corps = el('span', 'ni-corps');
    corps.append(el('strong', null, n.titre), el('span', null, n.message));
    const t = el('time', 'tiny subtle', depuis(n.date)); t.dateTime = n.date;
    corps.appendChild(t);
    a.append(ico, corps);
    if (!n.lue) { const p = el('span', 'ni-point'); p.setAttribute('aria-label', 'Non lue'); a.appendChild(p); }
    li.appendChild(a);
    return li;
  }

  function ligneNouveaute(p) {
    const li = el('li', 'nv');
    const a = el('a', 'nv-lien'); a.href = p.lien;
    const vignette = el('span', 'nv-img');
    if (p.image) { const img = document.createElement('img'); img.src = p.image; img.alt = ''; img.width = 56; img.height = 42; img.loading = 'lazy'; vignette.appendChild(img); }
    else vignette.appendChild(icone('package'));
    const corps = el('span', 'nv-corps');
    corps.append(el('strong', null, `${p.marque} ${p.nom}`));
    const ligne = el('span', 'nv-prix', `${prix.format(p.prix)} MAD`);
    if (p.prixAvant) { const s = el('s', 'tiny subtle', `${prix.format(p.prixAvant)} MAD`); ligne.append(' ', s); }
    corps.append(ligne, el('time', 'tiny subtle', `Mis en ligne ${depuis(p.date)}`));
    a.append(vignette, corps);
    li.appendChild(a);
    return li;
  }

  async function chargerCompte() {
    const r = await fetch('/Notifications/Panneau', { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
    if (!r.ok) return;
    const d = await r.json();
    nonLues = d.nonLues;
    voirNouveautes = d.nouveautes;
    liste.replaceChildren(...d.items.map(ligneNotif));
    vide.hidden = d.items.length > 0;
    majBadge();
    icones();
  }

  async function chargerNouveautes() {
    if (!voirNouveautes) { blocNouv.hidden = true; return; }
    const vu = lireVu();
    const r = await fetch(`/Notifications/Nouveautes${vu ? `?depuis=${vu}` : ''}`, { headers: { Accept: 'application/json' } });
    if (!r.ok) return;
    const d = await r.json();
    if (!vu) ecrireVu(Date.now());   // première visite : rien n'est compté comme « nouveau »
    nouveaux = vu ? d.nouveaux : 0;
    listeNouv.replaceChildren(...d.items.map(ligneNouveaute));
    blocNouv.hidden = d.items.length === 0;
    majBadge();
    icones();
  }

  // ── Ouverture / fermeture du panneau ──
  const ouvrir = () => {
    panneau.hidden = false;
    btn.setAttribute('aria-expanded', 'true');
    if (nouveaux > 0) { nouveaux = 0; ecrireVu(Date.now()); majBadge(); }
    panneau.querySelector('a, button, input')?.focus({ preventScroll: true });
  };
  const fermer = (rendreFocus) => {
    if (panneau.hidden) return;
    panneau.hidden = true;
    btn.setAttribute('aria-expanded', 'false');
    if (rendreFocus) btn.focus();
  };
  btn.addEventListener('click', () => (panneau.hidden ? ouvrir() : fermer(false)));
  document.addEventListener('click', (e) => { if (!racine.contains(e.target)) fermer(false); });
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !panneau.hidden) fermer(true); });

  toutLire?.addEventListener('click', async () => {
    const jeton = document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';
    const r = await fetch('/Notifications/ToutLire', { method: 'POST', credentials: 'same-origin', headers: { 'X-Requested-With': 'fetch', RequestVerificationToken: jeton } });
    if (!r.ok) return;
    nonLues = 0;
    liste.querySelectorAll('.non-lue').forEach((li) => { li.classList.remove('non-lue'); li.querySelector('.ni-point')?.remove(); });
    majBadge();
  });

  // ── Temps réel ──
  function recevoirNotif(n) {
    nonLues += 1;
    liste?.prepend(ligneNotif(n));
    while (liste && liste.children.length > 8) liste.lastElementChild.remove();
    if (vide) vide.hidden = true;
    majBadge();
    icones();
    window.toast?.(n.titre, !/refus|annul|rupture|suspendu/i.test(n.titre));
  }

  function recevoirNouveaute(p) {
    if (!voirNouveautes) return;
    if (listeNouv.querySelector(`a[href="${p.lien}"]`)) return;
    listeNouv.prepend(ligneNouveaute(p));
    while (listeNouv.children.length > 6) listeNouv.lastElementChild.remove();
    blocNouv.hidden = false;
    if (panneau.hidden) nouveaux += 1; else ecrireVu(Date.now());
    majBadge();
    icones();
    window.toast?.(`Nouveau : ${p.marque} ${p.nom}`, true);
  }

  let sondage = null;
  const sonder = () => { if (!sondage) sondage = setInterval(() => { if (auth) chargerCompte(); chargerNouveautes(); }, 60000); };

  async function connecter() {
    if (!window.signalR) { sonder(); return; }
    const cx = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/notifications')
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(signalR.LogLevel.None)
      .build();
    cx.on('notification', recevoirNotif);
    cx.on('nouveaute', recevoirNouveaute);
    cx.onreconnected(() => { if (auth) chargerCompte(); chargerNouveautes(); });   // rattrape ce qui est arrivé pendant la coupure
    cx.onclose(() => sonder());
    try { await cx.start(); } catch { sonder(); }
  }

  (async () => {
    try {
      if (auth) await chargerCompte();
      await chargerNouveautes();
    } catch { /* hors ligne : la cloche reste vide */ }
    connecter();
  })();
})();
