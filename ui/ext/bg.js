import { grab } from './grab.js';
export const APP = 'http://127.0.0.1:47613';
const ext = u => (u.match(/\.(png|jpe?g|webp)(\?|#|$)/i)?.[1] || 'png').toLowerCase().replace('jpeg', 'jpg');
const slug = s => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_|_$/g, '').slice(0, 90);
const safe = s => s.replace(/[\\/:*?"<>|]+/g, ' ').trim() || 'asset';

export async function detect(tabId, srcUrl) {
  const [r] = await chrome.scripting.executeScript({ target: { tabId }, func: grab, args: [srcUrl || null] });
  return r?.result;
}
// Mode Standard : image + nom exact enregistrés sur ce PC uniquement
export async function saveLocal(a) {
  await chrome.downloads.download({ url: a.url, filename: `Leonida Studio/${a.category}/${safe(a.name)}.${ext(a.url)}`, conflictAction: 'uniquify' });
}
// Mode Créateur : l'image passe par Leonida Studio (ouvert sur ce PC) qui la publie dans la banque partagée
export async function publish(a, key) {
  const blob = await (await fetch(a.url)).blob();
  const b64 = await new Promise(r => { const fr = new FileReader(); fr.onload = () => r(String(fr.result).split(',')[1]); fr.readAsDataURL(blob); });
  const res = await fetch(APP + '/publish', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Admin-Key': key },
    body: JSON.stringify({ id: slug(`${a.category}-${a.brand ? a.brand + '-' : ''}${a.name}`), name: a.name, brand: a.brand || '', is_standout: !!a.standout, category: a.category,
      tags: [...new Set(`${a.brand || ''} ${a.name}`.toLowerCase().split(/[^a-z0-9]+/).filter(t => t.length > 1))], image_base64: b64, file_ext: ext(a.url), source_url: a.source }) });
  const d = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(d.error || 'Leonida Studio est-il ouvert ?');
  return d;
}

chrome.runtime.onInstalled.addListener(() => chrome.contextMenus.create({ id: 'leonida', title: 'Leonida Studio : capturer cette image', contexts: ['image'] }));
chrome.contextMenus.onClicked.addListener(async (info, tab) => {
  try {
    const a = await detect(tab.id, info.srcUrl); if (!a?.url) throw new Error('Image introuvable');
    const { adminKey = '' } = await chrome.storage.local.get('adminKey');
    if (adminKey) await publish(a, adminKey); else await saveLocal(a);
    chrome.action.setBadgeText({ text: '✓', tabId: tab.id });
  } catch { chrome.action.setBadgeText({ text: '!', tabId: tab.id }); }
});
