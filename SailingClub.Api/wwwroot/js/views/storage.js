import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// The season we are in now, otherwise the latest one.
function currentSeason(seasons) {
  const today = new Date().toISOString().slice(0, 10);
  return seasons.find(s => s.startsOn <= today && today <= s.endsOn) ?? seasons[seasons.length - 1];
}

export const StorageView = defineView('#storage-tpl', () => ({
    seasons: [], seasonId: null, spaces: [], error: '', busy: false,
    showSpace: false, space: { code: '', area: '' },
    picking: null, boatSearch: '', boats: [], boatSearched: false,
    mapCheck: null,   // how the spaces differ from the boat park map (see BoatParkMap.cs)

    seasonName() { return this.seasons.find(s => s.seasonId === this.seasonId)?.name ?? ''; },
    taken() { return this.spaces.filter(s => s.allocationId).length; },
    // A rack comes back as several rows (one per boat, one to add another), so count spaces by id.
    spaceCount() { return new Set(this.spaces.map(s => s.storageSpaceId)).size; },

    async load() {
      this.error = '';
      try {
        if (!this.seasons.length) {
          this.seasons = await api('/seasons');
          this.seasonId = currentSeason(this.seasons)?.seasonId ?? null;
        }
        this.spaces = await api(`/storage/spaces?seasonId=${this.seasonId ?? ''}`);
        this.mapCheck = await api('/storage/map-check');
      } catch (e) { this.error = describeError(e); }
    },
    async addSpace() {
      this.busy = true; this.error = '';
      try {
        await api('/storage/spaces', { method: 'POST', body: { code: this.space.code, area: this.space.area || null, isActive: true } });
        toast('Space added');
        this.space = { code: '', area: this.space.area };
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    mapDiffers() { const c = this.mapCheck; return !!c && (c.missing.length > 0 || c.extra.length > 0 || c.changed > 0); },
    lostBoats() { return this.mapCheck ? this.mapCheck.extra.reduce((n, x) => n + x.allocations, 0) : 0; },
    async matchMap() {
      const lost = this.lostBoats();
      if (lost && !confirm(`Deleting the spaces that are not on the map also removes ${lost} allocation${lost === 1 ? '' : 's'} of boats to them. Carry on?`)) return;
      this.busy = true; this.error = '';
      try {
        const r = await api('/storage/match-map', { method: 'POST' });
        toast(`Spaces now match the map: ${r.added} added, ${r.deleted} deleted, ${r.updated} updated`);
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    startPick(s) { this.picking = s; this.boatSearch = ''; this.boats = []; this.boatSearched = false; this.findBoats(); },
    async findBoats() {
      try {
        const q = new URLSearchParams({ pageSize: 8 });
        if (this.boatSearch) q.set('search', this.boatSearch);
        this.boats = (await api(`/boats?${q}`)).items;
        this.boatSearched = true;
      } catch (e) { this.error = describeError(e); }
    },
    async allocate(boat) {
      this.error = '';
      try {
        await api('/storage/allocations', { method: 'POST', body: { storageSpaceId: this.picking.storageSpaceId, boatId: boat.boatId, seasonId: this.seasonId } });
        toast(`${this.picking.code} allocated to ${boat.name}`);
        this.picking = null;
        await this.load();
      } catch (e) { this.error = describeError(e); }
    },
    async release(s) {
      if (!confirm(`Release ${s.code} from ${s.boatName}?`)) return;
      this.error = '';
      try { await api(`/storage/allocations/${s.allocationId}`, { method: 'DELETE' }); toast('Space released'); await this.load(); }
      catch (e) { this.error = describeError(e); }
    }
}));
