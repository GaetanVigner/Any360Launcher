// Round 2 directions: an "A" that nods to the Xbox 360 era (green + blue) without copying it.
// Usage: node directions-v2.mjs   → brand/directions/v2-*.svg
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const dir = path.resolve(here, '../directions');
fs.mkdirSync(dir, { recursive: true });

// Palette: a lime green and a bright blue. Deliberately NOT Xbox green #107C10.
const G = { hi: '#A6E35A', mid: '#6BBE2D', lo: '#2F7D16' };
const B = { hi: '#6CC3FF', mid: '#1F8FE5', lo: '#0D5BB5' };
const SILVER = { hi: '#FFFFFF', lo: '#B9C4CF' };

const svg = (title, defs, body) =>
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" role="img" aria-label="${title}"><title>${title}</title><defs>${defs}</defs>${body}</svg>\n`;

// ---- D1 · Orbe : sphère verte→bleue tranchée par un A (le plus proche de l'esprit 360, le plus risqué)
const d1 = svg('Orbe A',
  `<radialGradient id="o" cx="0.36" cy="0.3" r="0.8"><stop offset="0" stop-color="${G.hi}"/><stop offset="0.45" stop-color="${G.mid}"/><stop offset="0.8" stop-color="${B.mid}"/><stop offset="1" stop-color="${B.lo}"/></radialGradient>
   <mask id="m"><rect width="100" height="100" fill="#fff"/>
     <g fill="none" stroke="#000" stroke-width="9" stroke-linecap="round">
       <path d="M22 90Q36 52 50 13Q64 52 78 90"/><path d="M33 64H67"/></g></mask>
   <radialGradient id="sh" cx="0.35" cy="0.25" r="0.35"><stop offset="0" stop-color="#fff" stop-opacity=".55"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient>`,
  `<g mask="url(#m)"><circle cx="50" cy="52" r="42" fill="url(#o)"/><circle cx="50" cy="52" r="42" fill="url(#sh)"/></g>`);

// ---- D2 · Anneau : A argent au centre d'un anneau en 4 quartiers (clin d'œil à l'anneau lumineux du bouton power)
const arc = (a0, a1, r) => {
  const p = (a) => [50 + r * Math.cos((a * Math.PI) / 180), 50 + r * Math.sin((a * Math.PI) / 180)].map((n) => n.toFixed(2)).join(' ');
  return `M${p(a0)}A${r} ${r} 0 0 1 ${p(a1)}`;
};
const quads = [[-90 + 8, -8, G.mid], [8, 90 - 8, B.mid], [90 + 8, 180 - 8, B.mid], [180 + 8, 270 - 8, G.mid]];
const d2 = svg('Anneau A',
  `<linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${SILVER.hi}"/><stop offset="1" stop-color="${SILVER.lo}"/></linearGradient>`,
  `<g fill="none" stroke-width="7" stroke-linecap="round">${quads.map(([a, b, c]) => `<path stroke="${c}" d="${arc(a, b, 43)}"/>`).join('')}</g>
   <path fill="url(#s)" d="M50 20L75 78H62.5L57.6 66H42.4L37.5 78H25ZM50 38.5L45.7 56H54.3Z" fill-rule="evenodd"/>`);

// ---- D3 · Lames : un X dont on a coupé les bras du haut → devient un A (lame verte + lame bleue)
const d3 = svg('Lames A',
  `<linearGradient id="g" x1="0" y1="1" x2="1" y2="0"><stop offset="0" stop-color="${G.lo}"/><stop offset="1" stop-color="${G.hi}"/></linearGradient>
   <linearGradient id="b" x1="1" y1="1" x2="0" y2="0"><stop offset="0" stop-color="${B.lo}"/><stop offset="1" stop-color="${B.hi}"/></linearGradient>`,
  `<path fill="url(#g)" d="M8 92C24 64 38 34 55 9L63 15C47 39 36 66 27 92Z"/>
   <path fill="url(#b)" d="M92 92C76 64 62 34 45 9L37 15C53 39 64 66 73 92Z"/>
   <path fill="#E6EDF5" d="M31 62H69L66 70H34Z"/>`);

for (const [k, v] of Object.entries({ 'v2-d1-orbe': d1, 'v2-d2-anneau': d2, 'v2-d3-lames': d3 })) {
  fs.writeFileSync(path.join(dir, `${k}.svg`), v);
}
console.log('round-2 directions written to', dir);
