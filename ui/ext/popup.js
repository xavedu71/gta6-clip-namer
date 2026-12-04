import { detect, saveLocal, publish } from './bg.js';
const $ = s => document.querySelector(s);
let asset = null;
const setMode = key => { $('#mode').textContent = key ? 'Mode Créateur' : 'Mode Standard'; $('#mode').classList.toggle('creator', !!key); $('#go').textContent = key ? 'Publier dans la banque partagée' : 'Télécharger en haute qualité'; };
const { adminKey = '' } = await chrome.storage.local.get('adminKey');
setMode(adminKey);
const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
try {
  asset = await detect(tab.id);
  if (asset?.url) { $('#name').value = asset.name; $('#cat').value = asset.category; $('#prev').src = asset.url; $('#prev').onload = () => ($('#size').textContent = `${$('#prev').naturalWidth} × ${$('#prev').naturalHeight} px`); }
  else $('#msg').textContent = 'Aucune image trouvée sur cette page (clic droit sur une image → « Leonida Studio : capturer cette image »).';
} catch { $('#msg').textContent = 'Page non accessible à l\'extension.'; }
$('#go').onclick = async () => {
  if (!asset?.url) return;
  const a = { ...asset, name: $('#name').value.trim() || asset.name, category: $('#cat').value, brand: $('#brand').value.trim(), standout: $('#star').checked };
  const { adminKey: k = '' } = await chrome.storage.local.get('adminKey');
  $('#msg').textContent = k ? 'Publication…' : 'Téléchargement…';
  try { if (k) await publish(a, k); else await saveLocal(a); $('#msg').textContent = k ? '✓ Publié dans la banque partagée' : '✓ Enregistré dans Téléchargements/Leonida Studio'; }
  catch (e) { $('#msg').textContent = '✖ ' + (/fetch/i.test(e.message) ? 'Ouvre Leonida Studio sur ce PC, puis réessaie.' : e.message); }
};
$('#saveKey').onclick = async () => {
  const key = $('#key').value.trim(); if (!key) return;
  await chrome.storage.local.set({ adminKey: key }); setMode(key); $('#key').value = '';
  $('#msg').textContent = '✓ Mode Créateur : la clé sera vérifiée par le serveur à la première publication.';
};
$('#clearKey').onclick = async () => { await chrome.storage.local.remove('adminKey'); setMode(''); $('#msg').textContent = 'Mode Standard'; };
