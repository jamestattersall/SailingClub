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
    // The boats in a space: a rack lists any number, any other space holds one or none.
    boatsOf(i) {
      if (!i) return [];
      if (i.rack) return i.boats ?? [];
      return i.boatName ? [{ name: i.boatName, sailNumber: i.sailNumber, boatClass: i.boatClass, owner: i.owner, mine: i.mine, insurance: i.insurance }] : [];
    },
    taken() { return Object.values(this.spaces).reduce((n, s) => n + this.boatsOf(s).length, 0); },
    hasMine() { return Object.values(this.spaces).some(s => this.boatsOf(s).some(b => b.mine)); },
    matchesBoat(b, q) { return [b.name, b.sailNumber, b.boatClass, b.owner].some(v => v && String(v).toLowerCase().includes(q)); },
    matches(slot) {
      const q = this.search.trim().toLowerCase();
      if (!q) return false;
      return slot.code.toLowerCase().includes(q) || this.boatsOf(this.info(slot)).some(b => this.matchesBoat(b, q));
    },
    hits() { return this.plan ? this.plan.slots.filter(s => this.matches(s)) : []; },
    // After typing in the search box, bring the first match into view.
    async findBoat() {
      await this.$nextTick();
      document.querySelector('.park-map .slot.hit')?.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'smooth' });
    },

    slotClass(slot) {
      const i = this.info(slot), boats = this.boatsOf(i);
      return {
        taken: boats.length > 0, mine: boats.some(b => b.mine), hit: this.matches(slot),
        expired: boats.some(b => b.insurance === 'Expired'), unset: !i, inactive: !!i && !i.active,
        sel: this.chosen?.code === slot.code
      };
    },
    turn(item) { return item.rotate ? `rotate(${item.rotate} ${item.x} ${item.y})` : null; },
    tip(slot) {
      const i = this.info(slot);
      if (!i) return `${slot.code}: not set up as a storage space yet`;
      if (i.rack) {
        const boats = this.boatsOf(i);
        return `${slot.label}: ${boats.length === 1 ? '1 boat' : boats.length + ' boats'}` +
          boats.map(b => `\n${[b.name, b.boatClass, b.sailNumber].filter(Boolean).join(' ')} (${b.owner})`).join('');
      }
      if (!i.boatName) return `${slot.code}: free`;
      return `${slot.code}: ${[i.boatName, i.boatClass, i.sailNumber].filter(Boolean).join(' ')} (${i.owner})`;
    },
    choose(slot) { this.chosen = this.chosen?.code === slot.code ? null : { ...slot, ...this.info(slot) }; },

    // The text drawn in a space: its number, and the boat's name, class and sail number when it is taken. A rack shows its
    // name and a line for each boat on it.
    texts(slot) {
      const i = this.info(slot), { x, y, w, h } = slot, out = [];
      const boat = i?.boatName;
      if (slot.rack) {               // a rack: its name, then owner and boat for as many boats as fit
        out.push({ text: slot.label, x: x + 5, y: y + 16, size: 13, cls: 'n' });
        const boats = this.boatsOf(i), room = Math.floor((h - 26) / 11), max = fits(w - 8, 9);
        const shown = boats.length > room ? room - 1 : boats.length;
        boats.slice(0, shown).forEach((b, n) =>
          out.push({ text: wrap(`${b.owner}: ${b.name}`, max, 1)[0], x: x + 5, y: y + 30 + n * 11, size: 9 }));
        if (shown < boats.length) out.push({ text: `and ${boats.length - shown} more`, x: x + 5, y: y + 30 + shown * 11, size: 9, cls: 'b' });
        if (i && !boats.length) out.push({ text: 'No boats yet', x: x + 5, y: y + 30, size: 9 });
      } else if (w > h * 1.5) {      // a wide space (M15 and M16): number on the left, boat beside it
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
