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

    seasonName() { return this.seasons.find(s => s.seasonId === this.seasonId)?.name ?? ''; },
    taken() { return this.spaces.filter(s => s.allocationId).length; },

    async load() {
      this.error = '';
      try {
        if (!this.seasons.length) {
          this.seasons = await api('/seasons');
          this.seasonId = currentSeason(this.seasons)?.seasonId ?? null;
        }
        this.spaces = await api(`/storage/spaces?seasonId=${this.seasonId ?? ''}`);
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
