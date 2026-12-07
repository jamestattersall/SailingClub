import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const blank = () => ({ boatId: null, ownerMemberId: null, ownerName: '', name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null });

// Today as yyyy-mm-dd in local time (toISOString would shift it by the time zone).
const pad = n => String(n).padStart(2, '0');
const todayIso = () => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`; };

export const BoatsView = defineView('#boats-tpl', () => ({
    boatTypes: [], items: [], total: 0, page: 1, pageSize: 25, search: '', loading: false,
    editing: false, form: blank(), ownerSearch: '', owners: [], error: '', busy: false,
    // Storage spaces: the Space column shows each boat's space for the chosen season (the current one to start with).
    seasons: [], seasonId: null,
    spaceFor: null,    // the boat whose Space panel is open
    spaces: [], spaceId: '', spaceError: '',

    insuranceNote(b) {
      if (!b.insuranceExpiresOn) return '';
      const today = new Date(new Date().toISOString().slice(0, 10));
      const days = (new Date(b.insuranceExpiresOn) - today) / 86400000;
      return days < 0 ? 'Expired' : days <= 30 ? 'Expires soon' : '';
    },
    async load() {
      this.loading = true;
      try {
        if (!this.boatTypes.length) this.boatTypes = await api('/boat-types');
        if (!this.seasons.length) {
          this.seasons = await api('/seasons');
          const today = todayIso();
          this.seasonId = (this.seasons.find(s => s.startsOn <= today && today <= s.endsOn) ?? this.seasons[this.seasons.length - 1])?.seasonId ?? null;
        }
        const q = new URLSearchParams({ page: this.page, pageSize: this.pageSize });
        if (this.search) q.set('search', this.search);
        if (this.seasonId) q.set('seasonId', this.seasonId);
        const r = await api(`/boats?${q}`); this.items = r.items; this.total = r.total;
      }
      catch (e) { toast(describeError(e), 'error'); }
      finally { this.loading = false; }
    },
    // The table's rows: the boats, with the edit form just below the boat being edited, or first of all for a new boat,
    // so the form opens in view rather than below the whole list.
    // A boat's Space panel goes in the same place.
    rows() {
      const out = [];
      if (this.editing && !this.form.boatId) out.push({ key: 'form-new', form: true });
      for (const b of this.items) {
        out.push({ key: 'boat-' + b.boatId, boat: b });
        if (this.editing && this.form.boatId === b.boatId) out.push({ key: 'form-' + b.boatId, form: true });
        if (this.spaceFor === b.boatId) out.push({ key: 'space-' + b.boatId, space: b });
      }
      return out;
    },
    isEditing(b) { return this.editing && this.form.boatId === b.boatId; },
    isOpen(b) { return this.isEditing(b) || this.spaceFor === b.boatId; },
    seasonName() { return this.seasons.find(s => s.seasonId === this.seasonId)?.name ?? ''; },
    startNew() { this.spaceFor = null; this.form = blank(); this.owners = []; this.ownerSearch = ''; this.error = ''; this.editing = true; },
    typeFee() { return this.boatTypes.find(t => t.boatTypeId === Number(this.form.boatTypeId))?.annualStorageFee; },
    // Clicking Edit on the boat already open closes its form.
    edit(b) {
      if (this.isEditing(b)) { this.editing = false; return; }
      this.spaceFor = null;
      this.form = { ...b, sailNumber: b.sailNumber ?? '', boatClass: b.boatClass ?? '', boatTypeId: b.boatTypeId ?? '', insurerName: b.insurerName ?? '', insurancePolicyNumber: b.insurancePolicyNumber ?? '' };
      this.owners = []; this.ownerSearch = ''; this.error = ''; this.editing = true;
    },
    async findOwners() {
      try {
        const q = new URLSearchParams({ status: 'Active', pageSize: 6 });
        if (this.ownerSearch) q.set('search', this.ownerSearch);
        this.owners = (await api(`/members?${q}`)).items;
      } catch (e) { this.error = describeError(e); }
    },
    chooseOwner(m) { this.form.ownerMemberId = m.memberId; this.form.ownerName = `${m.lastName}, ${m.firstName}`; this.owners = []; },
    async save() {
      if (!this.form.ownerMemberId) { this.error = 'Choose the boat\'s owner.'; return; }
      if (!this.form.boatTypeId) { this.error = 'Choose the boat type.'; return; }
      this.busy = true; this.error = '';
      try {
        const body = {
          ownerMemberId: this.form.ownerMemberId, name: this.form.name,
          sailNumber: this.form.sailNumber || null, boatClass: this.form.boatClass || null, boatTypeId: Number(this.form.boatTypeId),
          insurerName: this.form.insurerName || null, insurancePolicyNumber: this.form.insurancePolicyNumber || null,
          insuranceExpiresOn: this.form.insuranceExpiresOn || null
        };
        if (this.form.boatId) await api(`/boats/${this.form.boatId}`, { method: 'PUT', body });
        else await api('/boats', { method: 'POST', body });
        toast('Boat saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    // ---- Storage space for the chosen season: allocate, move to another space, or release.
    async openSpace(b) {
      this.spaceError = '';
      if (this.spaceFor === b.boatId) { this.spaceFor = null; return; }
      this.editing = false;
      this.spaceFor = b.boatId; this.spaceId = '';
      if (b.status !== 'Stored' || !this.seasonId) return;
      try { this.spaces = await api(`/storage/spaces?seasonId=${this.seasonId}`); }
      catch (e) { this.spaceError = describeError(e); }
    },
    // Spaces in use and not taken for the season, in area order (as the server sends them).
    freeSpaces() { return this.spaces.filter(s => s.isActive && !s.allocationId); },
    changeSeason() { this.spaceFor = null; this.page = 1; this.load(); },
    async setSpace(b, storageSpaceId) {
      if (storageSpaceId === null && !confirm(`Release ${b.space} from ${b.name} for ${this.seasonName()}? There is no refund of the storage fee.`)) return;
      this.busy = true; this.spaceError = '';
      try {
        const r = await api(`/storage/boats/${b.boatId}/space`, { method: 'PUT', body: { seasonId: this.seasonId, storageSpaceId } });
        const had = b.space;
        b.space = r.space;
        toast(r.space ? `${b.name} ${had ? 'moved to' : 'given'} space ${r.space}` : `${had} released`);
        this.spaceFor = null;
      } catch (e) { this.spaceError = describeError(e); }
      finally { this.busy = false; }
    },

    async remove() {
      if (!confirm(`Delete ${this.form.name}? This cannot be undone.`)) return;
      try { await api(`/boats/${this.form.boatId}`, { method: 'DELETE' }); toast('Boat deleted'); this.editing = false; await this.load(); }
      catch (e) { this.error = describeError(e); }
    }
}));
