// Fonction injectée dans la page : meilleure image (sans perte de qualité), nom exact nettoyé et catégorie.
export function grab(srcUrl) {
  const abs = u => { try { return new URL(u, location.href).href; } catch { return ''; } };
  const isImg = u => /\.(png|jpe?g|webp|avif|gif)(\?|#|$)/i.test(u) || /\/revision\/latest/.test(u);
  // liens d'origine : retire les miniatures des wikis (scale-to-width, ?width=, -300x200…)
  const original = u => u
    .replace(/\/revision\/latest\/(scale-to-width-down|scale-to-width|thumbnail|smart)\/[^?]*/i, '/revision/latest')
    .replace(/([?&])(width|w|height|h|resize|fit|quality|q)=[^&]*/gi, '$1').replace(/[?&]+$/, '')
    .replace(/-\d{2,4}x\d{2,4}(\.(png|jpe?g|webp))/i, '$1')
    .replace(/\/thumb\/(.+?\.(png|jpe?g|webp))\/\d+px-[^/]+$/i, '/$1');
  const fromSrcset = s => (s || '').split(',').map(p => p.trim().split(/\s+/)).filter(p => p[0])
    .map(([u, d]) => ({ u: abs(u), v: parseFloat(d) || 1 })).sort((a, b) => b.v - a.v)[0]?.u || '';
  let img = srcUrl ? [...document.images].find(i => i.currentSrc === srcUrl || i.src === srcUrl) : null;
  if (!img) img = [...document.images].filter(i => i.naturalWidth * i.naturalHeight > 40000).sort((a, b) => b.naturalWidth * b.naturalHeight - a.naturalWidth * a.naturalHeight)[0];
  const cands = [];
  if (img) {
    const link = img.closest('a')?.href;
    if (link && isImg(link)) cands.push(abs(link));
    cands.push(fromSrcset(img.getAttribute('srcset') || img.getAttribute('data-srcset')));
    for (const k of ['data-src', 'data-original', 'data-image', 'data-full']) if (img.getAttribute(k)) cands.push(abs(img.getAttribute(k)));
    cands.push(img.currentSrc || img.src);
  }
  if (srcUrl) cands.push(srcUrl);
  cands.push(document.querySelector('meta[property="og:image"]')?.content || '');
  const url = original(cands.find(u => u && !u.startsWith('data:')) || '');
  // nom exact : légende / alt / titre, sans préfixes parasites
  const raw = img?.closest('figure')?.querySelector('figcaption')?.textContent || img?.alt || img?.title
    || document.querySelector('h1')?.textContent || document.title;
  const name = String(raw || '').replace(/\.(png|jpe?g|webp|gif)$/i, '').replace(/^(fichier|file|image)\s*:\s*/i, '').replace(/_/g, ' ')
    .replace(/\b(grand theft auto (vi|6)|gta\s*(vi|6))\b\s*[-:–|]?\s*/gi, '').replace(/\s*[|–—-]\s*[^|–—-]*(wiki|fandom|wikia|gamepedia|ign|gtabase)[^|–—-]*$/i, '')
    .replace(/\s+/g, ' ').trim().slice(0, 120);
  const ctx = (location.href + ' ' + document.title + ' ' + [...document.querySelectorAll('.breadcrumb a, nav a, .page-header__categories a')].map(a => a.textContent).join(' ')).toLowerCase();
  const category = /weapon|arme|gun|rifle|pistol|shotgun|smg|sniper|melee/.test(ctx) ? 'armes'
    : /vehic|voiture|car\b|cars\b|bike|moto|boat|bateau|plane|avion|helicop/.test(ctx) ? 'vehicules'
    : /character|personnage|npc|protagonist/.test(ctx) ? 'personnages'
    : /\bhud\b|interface|icon|icône|blip|minimap/.test(ctx) ? 'interface_hud'
    : /badge|logo|effect|effet|emblem/.test(ctx) ? 'effets_badges' : 'items';
  return { url, name: name || 'asset', category, width: img?.naturalWidth || 0, height: img?.naturalHeight || 0, source: location.href };
}
