import { markRaw } from 'vue';
import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// The boat park map (#/me/boat-park). The layout is the plan in /data/boat-park-map.json (see BoatParkMap.cs): every space
// with its code and position, plus the buildings, tracks and shore. Who is in each space comes from /api/boat-park/map.
let planCache = null;
async function loadPlan() {
  if (planCache) return planCache;
  const res = await fetch('/data/boat-park-map.json');
  if (!res.ok) throw { detail: 'The boat park map could not be loaded. Try again later.' };
  return (planCache = markRaw(await res.json()));
}

// Splits text into at most `lines` lines of at most `max` characters, breaking at spaces where it can (a word too long for
// a line is hyphenated). If it does not all fit, the last line ends with "…".
function wrap(text, max, lines) {
  const out = [];
  let rest = String(text ?? '').trim();
  while (rest && out.length < lines) {
    if (rest.length <= max) { out.push(rest); rest = ''; break; }
    const cut = rest.lastIndexOf(' ', max);
    if (cut > 0) { out.push(rest.slice(0, cut).trim()); rest = rest.slice(cut).trim(); }
    else { out.push(rest.slice(0, max - 1) + '-'); rest = rest.slice(max - 1); }
  }
  if (rest && out.length) out[out.length - 1] = out[out.length - 1].slice(0, Math.max(1, max - 1)) + '…';
  return out;
}

// Characters that fit across `width` units at a font size (the map's text is a narrow sans-serif).
const fits = (width, size) => Math.max(2, Math.floor(width / (size * 0.52)));

export const BoatParkMapView = defineView('#boat-park-map-tpl', () => ({
    plan: null, seasons: [], seasonId: null, spaces: {}, error: '', search: '', chosen: null,
    fit: true,   // opens showing the whole park; Zoom in shows it full size, scrolling sideways

    async load() {
      this.error = '';
      try {
        this.plan = await loadPlan();
        await this.loadSeason();
      } catch (e) { this.error = describeError(e); }
    },
    async loadSeason() {
      const d = await api('/boat-park/map' + (this.seasonId ? `?seasonId=${this.seasonId}` : ''));
      this.seasons = d.seasons; this.seasonId = d.seasonId;
      this.spaces = Object.fromEntries(d.spaces.map(s => [s.code.toUpperCase(), s]));
      this.chosen = null;
    },
    async changeSeason() {
      this.error = '';
      try { await this.loadSeason(); } catch (e) { this.error = describeError(e); }
    },

    info(slot) { return this.spaces[slot.code.toUpperCase()]; },
    taken() { return Object.values(this.spaces).filter(s => s.boatName).length; },
    hasMine() { return Object.values(this.spaces).some(s => s.mine); },
    matches(slot) {
      const q = this.search.trim().toLowerCase();
      if (!q) return false;
      const i = this.info(slot);
      return [slot.code, i?.boatName, i?.sailNumber, i?.boatClass, i?.owner].some(v => v && String(v).toLowerCase().includes(q));
    },
    hits() { return this.plan ? this.plan.slots.filter(s => this.matches(s)) : []; },
    // After typing in the search box, bring the first match into view.
    async findBoat() {
      await this.$nextTick();
      document.querySelector('.park-map .slot.hit')?.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'smooth' });
    },

    slotClass(slot) {
      const i = this.info(slot);
      return {
        taken: !!i?.boatName, mine: !!i?.mine, hit: this.matches(slot),
        expired: i?.insurance === 'Expired', unset: !i, inactive: !!i && !i.active,
        sel: this.chosen?.code === slot.code
      };
    },
    turn(item) { return item.rotate ? `rotate(${item.rotate} ${item.x} ${item.y})` : null; },
    tip(slot) {
      const i = this.info(slot);
      if (!i) return `${slot.code}: not set up as a storage space yet`;
      if (!i.boatName) return `${slot.code}: free`;
      return `${slot.code}: ${[i.boatName, i.boatClass, i.sailNumber].filter(Boolean).join(' ')} (${i.owner})`;
    },
    choose(slot) { this.chosen = this.chosen?.code === slot.code ? null : { ...slot, ...this.info(slot) }; },

    // The text drawn in a space: its number, and the boat's name, class and sail number when it is taken.
    texts(slot) {
      const i = this.info(slot), { x, y, w, h } = slot, out = [];
      const boat = i?.boatName;
      if (w > h * 1.5) {             // a wide space (Rack 3's canoe racks, M15 and M16): number on the left, boat beside it
        const n = h < 30 ? 12 : 15;
        out.push({ text: slot.label, x: x + 5, y: y + h / 2 + n * 0.35, size: n, cls: 'n' });
        if (boat) {
          const left = x + 10 + slot.label.length * n * 0.6, room = x + w - 4 - left;
          if (h < 30) out.push({ text: wrap([boat, i.sailNumber].filter(Boolean).join(' '), fits(room, 10), 1)[0], x: left, y: y + h / 2 + 3.5, size: 10 });
          else {
            out.push({ text: wrap(boat, fits(room, 11), 1)[0], x: left, y: y + h / 2 - 3, size: 11 });
            const more = [i.boatClass, i.sailNumber].filter(Boolean).join(' ');
            if (more) out.push({ text: wrap(more, fits(room, 10), 1)[0], x: left, y: y + h / 2 + 11, size: 10 });
          }
        }
      } else if (h < 60) {           // a rack cell: letter top left, boat underneath
        out.push({ text: slot.label, x: x + 4, y: y + 13, size: 11, cls: 'n' });
        if (boat) {
          out.push({ text: wrap(boat, fits(w - 6, 9), 1)[0], x: x + 4, y: y + 26, size: 9 });
          if (i.sailNumber) out.push({ text: wrap(i.sailNumber, fits(w - 6, 9), 1)[0], x: x + 4, y: y + 37, size: 9 });
        }
      } else {                       // a dinghy space: number at the top, then name, class and sail number
        const cx = x + w / 2, max = fits(w - 6, 10);
        out.push({ text: slot.label, x: cx, y: y + 19, size: 16, cls: 'n', anchor: 'middle' });
        if (boat) {
          let ty = y + 35;
          for (const line of wrap(boat, max, 3)) { out.push({ text: line, x: cx, y: ty, size: 10, cls: 'b', anchor: 'middle' }); ty += 12; }
          for (const extra of [i.boatClass, i.sailNumber]) {
            if (!extra || ty > y + h - 6) continue;
            out.push({ text: wrap(extra, max, 1)[0], x: cx, y: ty, size: 10, anchor: 'middle' }); ty += 12;
          }
        }
      }
      return out;
    }
}));
