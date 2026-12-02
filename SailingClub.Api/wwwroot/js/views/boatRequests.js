import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// Boat park requests (#/boat-requests): boats waiting for a space, from members and from people applying to join.
// Allocating a space charges the storage fee (for someone joining, it issues their membership invoice); declining tells
// the owner, and someone joining then chooses to join without a space or to cancel.
export const BoatRequestsView = defineView('#boat-requests-tpl', () => ({
    data: null, error: '', busy: false,
    chosen: {},    // boatId -> storageSpaceId picked in that row
    declining: null, reason: '',

    async load() {
      this.error = '';
      try { this.data = await api('/boat-requests'); }
      catch (e) { this.error = describeError(e); }
    },
    spaceLabel(s) { return s.area ? `${s.code} (${s.area})` : s.code; },
    async allocate(r) {
      const spaceId = Number(this.chosen[r.boatId]);
      if (!spaceId) { this.error = `Choose a space for ${r.name} first.`; return; }
      this.busy = true; this.error = '';
      try {
        await api(`/boat-requests/${r.boatId}/allocate`, { method: 'POST', body: { storageSpaceId: spaceId } });
        toast(r.joiningAs ? `Space allocated to ${r.name}. ${r.ownerName} has been emailed about their invoice.` : `Space allocated to ${r.name}, and the owner told.`);
        delete this.chosen[r.boatId];
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    startDecline(r) { this.declining = r; this.reason = ''; this.error = ''; },
    async decline() {
      const r = this.declining;
      this.busy = true; this.error = '';
      try {
        await api(`/boat-requests/${r.boatId}/decline`, { method: 'POST', body: { reason: this.reason.trim() || null } });
        toast(`Request for ${r.name} declined, and the owner told.`);
        this.declining = null;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
