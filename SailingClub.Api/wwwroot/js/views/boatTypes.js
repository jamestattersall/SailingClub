import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ boatTypeId: null, name: '', annualStorageFee: 0, isActive: true });

export const BoatTypesView = defineView('#boat-types-tpl', () => ({
    items: [], editing: false, form: blank(), error: '', busy: false,
    async load() { try { this.items = await api('/boat-types'); } catch (e) { this.error = describeError(e); } },
    // The table's rows, with the form just below the type being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.items, t => t.boatTypeId, this.editing ? this.form.boatTypeId : undefined); },
    startNew() { this.form = blank(); this.error = ''; this.editing = true; },
    edit(t) { this.form = { ...t }; this.error = ''; this.editing = true; },
    async save() {
      this.busy = true; this.error = '';
      try {
        const body = { name: this.form.name, annualStorageFee: this.form.annualStorageFee, isActive: this.form.isActive };
        if (this.form.boatTypeId) await api(`/boat-types/${this.form.boatTypeId}`, { method: 'PUT', body });
        else await api('/boat-types', { method: 'POST', body });
        toast('Boat type saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
