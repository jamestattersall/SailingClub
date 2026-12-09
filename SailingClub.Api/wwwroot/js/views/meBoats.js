import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { blankBoat, boatBody } from '../boatForm.js';
import { formRows } from '../formRows.js';

// My boats (#/me/boats, or #/as/{id}/boats for staff acting for a member). A new boat is a request to the boat park
// manager: nothing is charged until a space is allocated. Members keep each boat's details and insurance up to date here,
// and remove a boat they take away (its space is released; no refund, and it is not charged at the next renewal).
export const MeBoatsView = defineView('#me-boats-tpl', () => ({
    data: null, error: '', busy: false,
    editing: null, formError: '',

    where(b) {
      if (b.status === 'Requested') return 'Waiting for the boat park manager';
      if (b.status === 'Declined') return 'No space available';
      return b.storageSpace ? 'Space ' + b.storageSpace : 'No space allocated yet';
    },
    // The table's rows, with the form just below the boat being edited, or at the end for a new request (just above
    // where its button was), so it opens in view.
    rows() { return formRows(this.data?.boats ?? [], b => b.boatId, this.editing ? this.editing.boatId : undefined, { newAt: 'end' }); },
    fee() { return this.data?.boatTypes.find(t => t.boatTypeId === Number(this.editing?.boatTypeId))?.annualStorageFee; },

    async load() {
      try { this.data = await api('/me/boats'); }
      catch (e) { this.error = describeError(e); }
    },
    startRequest() { this.formError = ''; this.editing = { ...blankBoat(), boatId: null, typeLocked: false, typeName: '' }; },
    edit(b) {
      this.formError = '';
      this.editing = {
        boatId: b.boatId, name: b.name, sailNumber: b.sailNumber ?? '', boatClass: b.boatClass ?? '', boatTypeId: b.boatTypeId ?? '',
        insurerName: b.insurerName ?? '', insurancePolicyNumber: b.insurancePolicyNumber ?? '', insuranceExpiresOn: b.insuranceExpiresOn ?? null,
        typeLocked: b.boatTypeId != null, typeName: b.boatTypeName ?? ''
      };
    },
    async save() {
      const f = this.editing;
      if (!f.boatTypeId) { this.formError = 'Choose the boat type.'; return; }
      this.busy = true; this.formError = '';
      try {
        this.data = await api(f.boatId ? `/me/boats/${f.boatId}` : '/me/boats', { method: f.boatId ? 'PUT' : 'POST', body: boatBody(f) });
        toast(f.boatId ? 'Boat saved' : 'Request sent to the boat park manager');
        this.editing = null;
      } catch (e) { this.formError = describeError(e); }
      finally { this.busy = false; }
    },
    async remove(b) {
      const question = b.status === 'Stored'
        ? `Remove ${b.name} from the club? Its space is released for someone else. There is no refund for the rest of this year, and it will not be charged when you renew.`
        : b.status === 'Requested' ? `Withdraw your request for a space for ${b.name}?` : `Clear ${b.name} from your list?`;
      if (!confirm(question)) return;
      this.busy = true; this.error = '';
      try {
        this.data = await api(`/me/boats/${b.boatId}/remove`, { method: 'POST' });
        toast(b.status === 'Stored' ? `${b.name} removed` : b.status === 'Requested' ? 'Request withdrawn' : 'Cleared');
        if (this.editing?.boatId === b.boatId) this.editing = null;
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
