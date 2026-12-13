// TechStore — interactions communes (sans framework).
(() => {
  'use strict';
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const icones = () => window.lucide && window.lucide.createIcons({ attrs: { 'aria-hidden': 'true' } });
  icones();

  // ── Navigation : état au scroll + menu mobile ──
  const nav = $('#nav');
  const onScroll = () => nav && nav.classList.toggle('scrolled', scrollY > 8);
  addEventListener('scroll', onScroll, { passive: true });
  onScroll();
  const toggle = $('#nav-toggle');
  toggle?.addEventListener('click', () => {
    const open = nav.classList.toggle('open');
    toggle.setAttribute('aria-expanded', String(open));
    toggle.setAttribute('aria-label', open ? 'Fermer le menu' : 'Ouvrir le menu');
  });
  // Fermer le menu compte au clic extérieur ou avec Échap
  document.addEventListener('click', (e) => {
    $$('details.user-menu[open]').forEach((d) => { if (!d.contains(e.target)) d.open = false; });
  });
  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape') return;
    $$('details.user-menu[open]').forEach((d) => { d.open = false; d.querySelector('summary')?.focus(); });
    if (nav?.classList.contains('open')) { nav.classList.remove('open'); toggle?.setAttribute('aria-expanded', 'false'); }
  });

  // ── Halo qui suit la souris sur les cartes .spot ──
  document.addEventListener('pointermove', (e) => {
    const card = e.target.closest?.('.spot');
    if (!card) return;
    const r = card.getBoundingClientRect();
    card.style.setProperty('--mx', `${e.clientX - r.left}px`);
    card.style.setProperty('--my', `${e.clientY - r.top}px`);
  }, { passive: true });

  // ── Apparition au scroll (repli si GSAP absent) ──
  const reveals = $$('.reveal');
  if (reduce || !('IntersectionObserver' in window)) {
    reveals.forEach((el) => el.classList.add('in'));
  } else {
    const io = new IntersectionObserver((entries) => {
      entries.forEach((en) => {
        if (!en.isIntersecting) return;
        const el = en.target;
        const delay = Math.min(Number(el.dataset.delay || 0), 400);
        setTimeout(() => el.classList.add('in'), delay);
        io.unobserve(el);
      });
    }, { rootMargin: '0px 0px -8% 0px', threshold: 0.08 });
    reveals.forEach((el) => io.observe(el));
  }

  // ── Toasts ──
  const zone = $('#toasts');
  const fermer = (t) => { t.classList.add('out'); setTimeout(() => t.remove(), 230); };
  const armer = (t) => {
    t.querySelector('button')?.addEventListener('click', () => fermer(t));
    setTimeout(() => t.isConnected && fermer(t), 6000);
  };
  $$('.toast', zone).forEach(armer);
  window.toast = (message, ok = true) => {
    const t = document.createElement('div');
    t.className = `toast ${ok ? 'toast-ok' : 'toast-danger'}`;
    t.innerHTML = `<span class="t-ico"><i data-lucide="${ok ? 'check' : 'triangle-alert'}"></i></span><p></p><button type="button" aria-label="Fermer"><i data-lucide="x"></i></button>`;
    t.querySelector('p').textContent = message;
    zone.appendChild(t);
    icones();
    armer(t);
  };

  // ── Ajout au panier sans rechargement (amélioration progressive : le formulaire marche sans JS) ──
  const jeton = () => $('input[name="__RequestVerificationToken"]')?.value;
  const compteur = $('#cart-count');
  document.addEventListener('submit', async (e) => {
    const form = e.target;
    if (!form.matches('[data-ajax-cart]')) return;
    e.preventDefault();
    const btn = form.querySelector('button[type="submit"]');
    btn?.classList.add('loading');
    btn && (btn.disabled = true);
    try {
      const rep = await fetch(form.action, {
        method: 'POST',
        body: new FormData(form),
        headers: { 'X-Requested-With': 'fetch', RequestVerificationToken: jeton() || '' },
      });
      if (!rep.ok) throw new Error(String(rep.status));
      const data = await rep.json();
      window.toast(data.message, data.succes);
      if (data.succes && compteur) {
        compteur.textContent = data.nombre;
        compteur.hidden = data.nombre === 0;
        compteur.classList.remove('bump');
        void compteur.offsetWidth;
        compteur.classList.add('bump');
        compteur.closest('a')?.setAttribute('aria-label', `Panier, ${data.nombre} article(s)`);
      }
    } catch {
      form.removeAttribute('data-ajax-cart');
      form.submit();
    } finally {
      btn?.classList.remove('loading');
      btn && (btn.disabled = false);
    }
  });

  // ── Actualisation automatique (paiement en cours de confirmation par Stripe), 5 fois maximum ──
  const actualiser = document.querySelector('[data-actualiser]');
  if (actualiser) {
    const n = Number(sessionStorage.getItem('ts_actualiser') || 0);
    if (n < 5) {
      sessionStorage.setItem('ts_actualiser', String(n + 1));
      setTimeout(() => location.reload(), Number(actualiser.dataset.actualiser) * 1000);
    }
  } else {
    sessionStorage.removeItem('ts_actualiser');
  }

  // ── Confirmation avant une action définitive (remplace onsubmit, interdit par la CSP) ──
  document.addEventListener('submit', (e) => {
    const msg = e.submitter?.dataset?.confirm || e.target.dataset?.confirm;
    if (msg && !window.confirm(msg)) { e.preventDefault(); e.stopImmediatePropagation(); }
  }, true);
  document.addEventListener('click', (e) => {
    if (e.target.closest('[data-print]')) window.print();
  });

  // ── État de chargement sur les formulaires classiques (évite le double envoi) ──
  document.addEventListener('submit', (e) => {
    const form = e.target;
    if (form.matches('[data-ajax-cart]') || e.defaultPrevented) return;
    if (window.jQuery && jQuery(form).data('validator') && !jQuery(form).valid()) return;
    const btn = e.submitter;
    if (btn && btn.classList.contains('btn') && !btn.matches('[data-no-loading]')) {
      setTimeout(() => { btn.classList.add('loading'); btn.setAttribute('aria-busy', 'true'); }, 0);
    }
  });

  // ── Sélecteur de quantité ──
  document.addEventListener('click', (e) => {
    const b = e.target.closest('[data-qty]');
    if (!b) return;
    const input = b.parentElement.querySelector('input');
    const min = Number(input.min || 1), max = Number(input.max || 99);
    input.value = Math.min(max, Math.max(min, Number(input.value || 1) + Number(b.dataset.qty)));
    input.dispatchEvent(new Event('change', { bubbles: true }));
  });
  $$('[data-autosubmit]').forEach((el) => el.addEventListener('change', () => el.form?.requestSubmit()));

  // ── Comparateur ──
  const bar = $('#compare-bar');
  if (bar) {
    const maj = () => {
      const coches = $$('input[name="ids"]:checked');
      bar.classList.toggle('show', coches.length > 0);
      $('#compare-n').textContent = coches.length;
      const go = $('#compare-go');
      go.disabled = coches.length < 2;
      go.setAttribute('aria-disabled', String(coches.length < 2));
    };
    document.addEventListener('change', (e) => {
      if (e.target.name !== 'ids') return;
      const coches = $$('input[name="ids"]:checked');
      if (coches.length > 4) { e.target.checked = false; window.toast('Vous pouvez comparer 4 produits au maximum.', false); }
      maj();
    });
    $('#compare-clear')?.addEventListener('click', () => { $$('input[name="ids"]:checked').forEach((c) => (c.checked = false)); maj(); });
    maj();
  }

  // ── Filtres catalogue sur mobile ──
  $('#filters-toggle')?.addEventListener('click', (e) => {
    const f = $('#filters');
    const open = f.classList.toggle('open');
    e.currentTarget.setAttribute('aria-expanded', String(open));
  });

  // ── Mots de passe : bouton « afficher », révélation animée, re-masquage, jauge de robustesse ──
  const reduitMouvement = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const DELAI_MASQUAGE = 15000;
  const GLYPHES = '01<>/{}[]#$%&*+=?ABCDEFabcdef0123456789';
  const OEIL = '<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><g class="pw-lid">' +
    '<path d="M2.06 12.35a1 1 0 0 1 0-.7 10.75 10.75 0 0 1 19.88 0 1 1 0 0 1 0 .7 10.75 10.75 0 0 1-19.88 0"/>' +
    '<circle class="pw-pupil" cx="12" cy="12" r="3"/></g><path class="pw-slash" d="M3 3l18 18" pathLength="1"/></svg>';

  document.querySelectorAll('input[type="password"]').forEach((champ) => {
    const enveloppe = document.createElement('div');
    enveloppe.className = 'pw-wrap';
    champ.parentNode.insertBefore(enveloppe, champ);
    enveloppe.appendChild(champ);

    const bouton = document.createElement('button');
    bouton.type = 'button';
    bouton.className = 'pw-toggle';
    bouton.setAttribute('aria-controls', champ.id);
    bouton.innerHTML = OEIL;
    enveloppe.appendChild(bouton);

    const calque = document.createElement('span');   // texte animé posé exactement sur le champ
    calque.className = 'pw-overlay';
    calque.setAttribute('aria-hidden', 'true');
    enveloppe.appendChild(calque);

    let minuteur = 0, anim = 0;
    const etat = (visible) => {
      bouton.setAttribute('aria-pressed', String(visible));
      bouton.setAttribute('aria-label', visible ? 'Masquer le mot de passe' : 'Afficher le mot de passe');
      enveloppe.classList.toggle('pw-visible', visible);
    };
    etat(false);

    const arreterAnim = () => { cancelAnimationFrame(anim); calque.textContent = ''; enveloppe.classList.remove('pw-anim'); };

    const masquer = () => {
      clearTimeout(minuteur); arreterAnim();
      if (champ.type === 'password') return;
      champ.type = 'password';
      etat(false);
    };

    const reveler = () => {
      champ.type = 'text';
      champ.setAttribute('autocapitalize', 'off'); champ.setAttribute('spellcheck', 'false');
      etat(true);
      clearTimeout(minuteur);
      minuteur = setTimeout(masquer, DELAI_MASQUAGE);   // jamais visible indéfiniment

      const texte = champ.value;
      // Animation « code » : seulement si tout le texte tient dans le champ (sinon on ne pourrait pas l'aligner).
      if (reduitMouvement || !texte || champ.scrollWidth > champ.clientWidth) return;
      const cs = getComputedStyle(champ);
      calque.style.font = cs.font; calque.style.letterSpacing = cs.letterSpacing;
      calque.style.paddingLeft = cs.paddingLeft;
      calque.style.left = cs.borderLeftWidth;
      enveloppe.classList.add('pw-anim');
      const pas = Math.min(30, 280 / texte.length), debut = performance.now();
      const image = (t) => {
        const ecoule = t - debut;
        let html = '', fini = true;
        for (let k = 0; k < texte.length; k++) {
          const depart = k * pas;
          if (ecoule < depart) { html += '<b class="m">•</b>'; fini = false; }
          else if (ecoule < depart + 110) {
            html += '<b class="g">' + GLYPHES[Math.floor(Math.random() * GLYPHES.length)].replace('<', '&lt;').replace('>', '&gt;') + '</b>'; fini = false;
          } else {
            const c = texte[k].replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
            html += '<b class="' + (ecoule < depart + 260 ? 'r' : '') + '">' + c + '</b>';
            if (ecoule < depart + 260) fini = false;
          }
        }
        calque.innerHTML = html;
        if (fini) arreterAnim(); else anim = requestAnimationFrame(image);
      };
      anim = requestAnimationFrame(image);
    };

    bouton.addEventListener('click', () => {
      bouton.classList.remove('pw-blink'); void bouton.offsetWidth; bouton.classList.add('pw-blink');
      if (champ.type === 'password') reveler(); else masquer();
      champ.focus({ preventScroll: true });
    });
    champ.addEventListener('input', () => {
      if (enveloppe.classList.contains('pw-anim')) arreterAnim();
      if (champ.type === 'text') { clearTimeout(minuteur); minuteur = setTimeout(masquer, DELAI_MASQUAGE); }
    });
    champ.form?.addEventListener('submit', masquer);   // toujours renvoyé masqué
    addEventListener('pagehide', masquer);
    document.addEventListener('visibilitychange', () => { if (document.hidden) masquer(); });

    // Jauge de robustesse (inscription) : mêmes règles que le serveur (Identity).
    const jauge = champ.dataset.robustesse && document.getElementById(champ.dataset.robustesse);
    if (!jauge) return;
    jauge.classList.add('actif');
    const niveau = jauge.querySelector('.pw-level');
    const regles = {
      longueur: (v) => v.length >= 8, majuscule: (v) => /[A-Z]/.test(v),
      minuscule: (v) => /[a-z]/.test(v), chiffre: (v) => /\d/.test(v),
    };
    const NIVEAUX = [null, ['Faible', 'f1'], ['Moyen', 'f2'], ['Bon', 'f3'], ['Fort', 'f4']];
    const evaluer = () => {
      const v = champ.value;
      let ok = 0;
      for (const [nom, test] of Object.entries(regles)) {
        const li = jauge.querySelector(`[data-regle="${nom}"]`);
        const valide = test(v);
        li.classList.toggle('ok', valide);
        if (valide) ok++;
      }
      const bonus = (v.length >= 12 ? 1 : 0) + (/[^A-Za-z0-9]/.test(v) ? 1 : 0);
      const seg = !v ? 0 : ok < 4 ? (ok <= 2 ? 1 : 2) : 3 + (bonus > 0 ? 1 : 0);
      jauge.dataset.niveau = seg ? NIVEAUX[seg][1] : '';
      const libelle = seg ? 'Robustesse : ' + NIVEAUX[seg][0] : '';
      if (niveau.textContent !== libelle) niveau.textContent = libelle;
    };
    champ.addEventListener('input', evaluer);
    evaluer();
  });

  // ── Banque de démonstration : mise en forme des champs et carte animée ──
  const formCarte = document.querySelector('[data-paiement-demo]');
  if (formCarte) {
    const num = formCarte.querySelector('#numero'), exp = formCarte.querySelector('#expiration'), cvc = formCarte.querySelector('#cvc');
    const carte = document.getElementById('cc-card'), vNum = document.getElementById('cc-number'),
      vExp = document.getElementById('cc-exp'), vCvc = document.getElementById('cc-cvc'), vMarque = document.getElementById('cc-brand');
    const majNumero = () => {
      const c = num.value.replace(/\D/g, '').slice(0, 16);
      num.value = c.replace(/(.{4})/g, '$1 ').trim();
      let html = '';
      for (let i = 0; i < 16; i++) {
        if (i && i % 4 === 0) html += ' ';
        html += i < c.length ? `<b>${c[i]}</b>` : '•';
      }
      vNum.innerHTML = html;
      vMarque.textContent = c.startsWith('4') ? 'VISA' : /^5[1-5]/.test(c) ? 'MASTERCARD' : 'CARTE';
    };
    let precedent = '';
    num.addEventListener('input', () => {
      const avant = precedent; majNumero(); precedent = num.value;
      // N'anime que le chiffre ajouté
      if (num.value.length < avant.length) vNum.querySelectorAll('b').forEach((b) => (b.style.animation = 'none'));
      else vNum.querySelectorAll('b').forEach((b, i, l) => { if (i < l.length - 1) b.style.animation = 'none'; });
    });
    exp.addEventListener('input', () => {
      let c = exp.value.replace(/\D/g, '').slice(0, 4);
      if (c.length >= 3) c = c.slice(0, 2) + '/' + c.slice(2);
      exp.value = c; vExp.textContent = c || 'MM/AA';
    });
    cvc.addEventListener('input', () => { cvc.value = cvc.value.replace(/\D/g, '').slice(0, 4); vCvc.textContent = cvc.value ? '•'.repeat(cvc.value.length) : '•••'; });
    cvc.addEventListener('focus', () => carte.classList.add('flip'));
    cvc.addEventListener('blur', () => carte.classList.remove('flip'));
    document.querySelectorAll('[data-carte]').forEach((b) => b.addEventListener('click', () => {
      num.value = b.dataset.carte; majNumero(); precedent = num.value;
      const d = new Date(); exp.value = String(d.getMonth() + 1).padStart(2, '0') + '/' + String((d.getFullYear() + 3) % 100).padStart(2, '0');
      vExp.textContent = exp.value; cvc.value = '123'; vCvc.textContent = '•••';
      formCarte.querySelector('button[type="submit"]').focus();
    }));
    formCarte.addEventListener('submit', () => { const b = formCarte.querySelector('button[type="submit"]'); b.disabled = true; b.textContent = 'Paiement en cours…'; });
  }
})();

// Formulaire « Nouveau produit » : aperçu local de la photo choisie (aucun envoi avant validation) + glisser-déposer.
(() => {
  const input = document.querySelector('input[type=file][data-apercu-photo]');
  if (!input) return;
  const img = document.getElementById(input.dataset.apercuPhoto);
  const vide = document.getElementById('photo-vide');
  const zone = document.getElementById('photo-zone');
  const info = document.getElementById('photo-info');
  let url = null;
  const afficher = () => {
    const f = input.files && input.files[0];
    if (url) { URL.revokeObjectURL(url); url = null; }
    if (!f) { img.hidden = true; vide.hidden = false; info.textContent = ''; zone.classList.remove('ok'); return; }
    const mo = f.size / 1048576;
    if (!/^image\/(jpeg|png|webp)$/.test(f.type)) info.textContent = 'Format refusé : choisissez une image JPEG, PNG ou WebP.';
    else if (mo > 3) info.textContent = `Image trop lourde (${mo.toFixed(1)} Mo) : 3 Mo maximum.`;
    else info.textContent = `${f.name} · ${mo < 1 ? Math.round(f.size / 1024) + ' Ko' : mo.toFixed(1) + ' Mo'}`;
    url = URL.createObjectURL(f);
    img.src = url; img.hidden = false; vide.hidden = true; zone.classList.add('ok');
  };
  input.addEventListener('change', afficher);
  ['dragenter', 'dragover'].forEach((t) => zone.addEventListener(t, (e) => { e.preventDefault(); zone.classList.add('survol'); }));
  ['dragleave', 'drop'].forEach((t) => zone.addEventListener(t, () => zone.classList.remove('survol')));
  zone.addEventListener('drop', (e) => {
    e.preventDefault();
    if (e.dataTransfer?.files?.length) { input.files = e.dataTransfer.files; input.dispatchEvent(new Event('change', { bubbles: true })); }
  });
})();


// ── Administration : actions groupées, galerie triable, calcul de remise ; fiche produit : galerie ──
(() => {
  // Barre d'actions groupées : visible dès qu'un produit est coché.
  const barre = document.querySelector('[data-bulk]');
  if (barre) {
    const items = [...document.querySelectorAll('[data-bulk-item]')];
    const tout = document.querySelector('[data-bulk-all]');
    const compte = barre.querySelector('[data-bulk-count]');
    const action = barre.querySelector('[data-bulk-action]');
    const maj = () => {
      const n = items.filter((c) => c.checked).length;
      compte.textContent = n;
      barre.hidden = n === 0;
      if (tout) { tout.checked = n > 0 && n === items.length; tout.indeterminate = n > 0 && n < items.length; }
    };
    items.forEach((c) => c.addEventListener('change', maj));
    tout?.addEventListener('change', () => { items.forEach((c) => (c.checked = tout.checked)); maj(); });
    barre.querySelector('[data-bulk-clear]')?.addEventListener('click', () => { items.forEach((c) => (c.checked = false)); maj(); });
    const champs = () => barre.querySelectorAll('[data-bulk-for]').forEach((el) => {
      const actif = el.dataset.bulkFor === action.value;
      el.hidden = !actif;
      el.querySelectorAll('input,select').forEach((i) => { i.disabled = !actif; i.required = actif && i.name !== 'promoFin'; });
    });
    action.addEventListener('change', champs);
    champs();
    maj();
  }

  // Galerie triable par glisser-déposer (les flèches restent disponibles au clavier).
  const liste = document.querySelector('[data-galerie-tri]');
  if (liste) {
    let tire = null;
    liste.addEventListener('dragstart', (e) => { tire = e.target.closest('.ga-item'); tire?.classList.add('dragging'); e.dataTransfer.effectAllowed = 'move'; });
    liste.addEventListener('dragend', () => { tire?.classList.remove('dragging'); liste.querySelectorAll('.drop-cible').forEach((x) => x.classList.remove('drop-cible')); });
    liste.addEventListener('dragover', (e) => {
      e.preventDefault();
      const cible = e.target.closest('.ga-item');
      if (!tire || !cible || cible === tire) return;
      const r = cible.getBoundingClientRect();
      const apres = (e.clientX - r.left) > r.width / 2;
      cible.parentNode.insertBefore(tire, apres ? cible.nextSibling : cible);
    });
    liste.addEventListener('drop', async (e) => {
      e.preventDefault();
      const ids = [...liste.querySelectorAll('.ga-item')].map((li) => li.dataset.id);
      const corps = new URLSearchParams();
      ids.forEach((id) => corps.append('ordre', id));
      const jeton = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
      const r = await fetch(liste.dataset.url, { method: 'POST', body: corps, headers: { 'X-Requested-With': 'fetch', 'RequestVerificationToken': jeton ?? '' } });
      if (r.ok) location.reload();
    });
  }

  // Formulaire produit : affiche le pourcentage de remise correspondant au prix promotionnel.
  const promo = document.querySelector('[data-promo-prix]');
  const prix = document.querySelector('input[name="Prix"]');
  const aide = document.getElementById('promo-calc');
  if (promo && prix && aide) {
    const texte = aide.textContent;
    const calc = () => {
      const p = parseFloat(prix.value.replace(',', '.')), q = parseFloat(promo.value.replace(',', '.'));
      if (!(p > 0) || !(q > 0)) { aide.textContent = texte; aide.style.color = ''; return; }
      if (q >= p) { aide.textContent = 'Le prix promotionnel doit être inférieur au prix normal.'; aide.style.color = 'var(--danger)'; return; }
      aide.textContent = `Remise de ${Math.round((1 - q / p) * 100)} % (${new Intl.NumberFormat('fr-FR').format(p - q)} MAD de moins).`;
      aide.style.color = 'var(--promo)';
    };
    promo.addEventListener('input', calc); prix.addEventListener('input', calc); calc();
  }

  // Fiche produit : les vignettes changent la grande photo.
  document.querySelectorAll('[data-galerie]').forEach((g) => {
    const grande = document.getElementById(g.dataset.galerie);
    g.addEventListener('click', (e) => {
      const b = e.target.closest('.pd-thumb');
      if (!b || !grande) return;
      grande.src = b.dataset.src;
      g.querySelectorAll('.pd-thumb').forEach((x) => x.setAttribute('aria-pressed', x === b ? 'true' : 'false'));
    });
  });
})();

// ── Copier une adresse (page Contact) et compteur de caractères ──
(() => {
  document.addEventListener('click', async (e) => {
    const b = e.target.closest('[data-copier]');
    if (!b) return;
    try { await navigator.clipboard.writeText(b.dataset.copier); window.toast?.('Adresse copiée : ' + b.dataset.copier, true); }
    catch { window.prompt('Copiez l’adresse :', b.dataset.copier); }
  });
  document.querySelectorAll('textarea[data-compteur]').forEach((t) => {
    const aide = document.querySelector(`[data-compteur-pour="${t.name}"]`);
    if (!aide) return;
    const max = t.maxLength;
    const maj = () => { const n = t.value.length; aide.textContent = n === 0 ? `${max.toLocaleString('fr-FR')} caractères au maximum.` : `${n.toLocaleString('fr-FR')} / ${max.toLocaleString('fr-FR')} caractères`; };
    t.addEventListener('input', maj); maj();
  });
})();
